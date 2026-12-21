using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class PaymentService(BusinessDbContext db, IPaymentGateway gateway, ICurrentActor current, IConfiguration config,
    TimeProvider time, ILogger<PaymentService> logger) : IPaymentService
{
    public const string Paystack = "Paystack";

    public async Task<PaymentInitializedDto> Initialize(InitializePaymentRequest request, CancellationToken ct)
    {
        var method = Parse.Name<PaymentMethod>(request.Method, "method");
        if (method == PaymentMethod.Paystack && !gateway.IsConfigured) throw new BusinessRuleException("Online payment is not available right now. Please choose Mobile Money or bank transfer.");
        PaymentAttempt attempt;
        string orderNumber;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockOrder(request.OrderId, ct);
            var order = await db.Orders.SingleAsync(x => x.Id == request.OrderId, ct);
            if (order.Status is not (OrderStatus.AwaitingConfirmation or OrderStatus.AwaitingPayment))
                throw new BusinessRuleException($"Order {order.OrderNumber} cannot take a payment while it is {order.Status}.");
            if (order.PaymentDueAt <= time.GetUtcNow()) throw new BusinessRuleException($"Order {order.OrderNumber} has expired. Please order again.");
            var open = await db.PaymentAttempts.Where(x => x.OrderId == order.Id && (x.Status == PaymentStatus.Pending || x.Status == PaymentStatus.Processing)).ToListAsync(ct);
            if (open.FirstOrDefault(x => x.Method == method && (method != PaymentMethod.Paystack || x.CheckoutUrl is not null)) is { } existing)
                return new(existing.Id, existing.Reference, existing.CheckoutUrl); // Asking twice must not create two payments.
            foreach (var stale in open)
            {
                if (stale is { Method: PaymentMethod.Paystack, CheckoutUrl: null })
                {
                    if (stale.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-1)) throw new ConflictException("Your payment link is being prepared. Please try again in a minute.");
                    stale.MarkFailed("The payment link was never created.");
                }
                // An issued Paystack link stays open because the customer can still pay with it.
                else if (stale.Method != PaymentMethod.Paystack) stale.MarkCancelled();
            }
            attempt = new PaymentAttempt(order.Id, $"PAY-{Guid.NewGuid():N}", method, order.TotalMinor, order.PaymentDueAt - time.GetUtcNow());
            db.PaymentAttempts.Add(attempt);
            if (order.Status == OrderStatus.AwaitingConfirmation) await db.Move(order, OrderStatus.AwaitingPayment, null, current.Actor, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            orderNumber = order.OrderNumber;
        }
        if (method != PaymentMethod.Paystack) return new(attempt.Id, attempt.Reference, null);

        try
        {
            // Paystack requires an email, which WhatsApp customers do not give us. example.com is reserved and receives nothing.
            var email = config["Paystack:CustomerEmail"] is { Length: > 0 } configured ? configured : $"{orderNumber.ToLowerInvariant()}@example.com";
            attempt.SetCheckoutUrl((await gateway.Start(attempt.Reference, email, attempt.AmountMinor, attempt.Currency, ct)).Url);
            await db.SaveChangesAsync(ct);
            return new(attempt.Id, attempt.Reference, attempt.CheckoutUrl);
        }
        catch (GatewayException ex)
        {
            logger.LogWarning("Paystack checkout could not be created: {Reason}", ex.Message);
            attempt.MarkFailed(ex.Message);
            await db.SaveChangesAsync(ct);
            throw new BusinessRuleException("The payment link could not be created. Please try again or choose another payment method.");
        }
    }

    public async Task<PaymentAttemptDto> Verify(string reference, CancellationToken ct)
    {
        var known = await db.PaymentAttempts.AsNoTracking().SingleOrDefaultAsync(x => x.Reference == reference && x.Method == PaymentMethod.Paystack, ct)
            ?? throw new NotFoundException("Payment not found.");
        if (known.CheckoutUrl is null || known.Status is PaymentStatus.Verified or PaymentStatus.Refunded) return Map.Compile()(known);
        var charge = await gateway.FindCharge(reference, ct);
        if (charge is null) return Map.Compile()(known);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockOrder(known.OrderId, ct);
        var attempt = await db.PaymentAttempts.SingleAsync(x => x.Id == known.Id, ct);
        if (attempt.Status is PaymentStatus.Verified or PaymentStatus.Refunded) return Map.Compile()(attempt);
        switch (charge.Status)
        {
            case "success":
                var problem = charge.Reference != attempt.Reference ? "reference" : charge.Currency != attempt.Currency ? "currency"
                    : charge.AmountMinor != attempt.AmountMinor ? "amount" : charge.Environment != "test" ? "environment" : charge.Id.Length == 0 ? "transaction id" : null;
                if (problem is null) await db.Settle(attempt, Paystack, charge.Id, charge.Environment, current.Actor, ct);
                else if (!await db.PaymentTransactions.AnyAsync(x => x.Provider == Paystack && x.Kind == TransactionKind.Charge && x.ExternalId == charge.Id, ct))
                {
                    db.PaymentTransactions.Add(new(attempt.Id, TransactionKind.Charge, TransactionState.Mismatch, Paystack, charge.Id, charge.AmountMinor,
                        Cut(charge.Currency, 3), Cut(charge.Environment, 20), current.Actor.Name, $"Paystack reported success but the {problem} does not match."));
                    db.Audit(current.Actor, "payment.mismatch", attempt.Id, "PaymentAttempt", $"{attempt.Reference}; {problem}");
                }
                break;
            case "failed" or "reversed" when attempt.IsOpen:
                attempt.MarkFailed($"Paystack reported {charge.Status}.");
                break;
            // Anything else, including "abandoned", can still be completed by the customer.
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Map.Compile()(attempt);
    }

    public async Task<PaymentAttemptDto> Refund(Guid attemptId, RefundRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 300) throw new BusinessRuleException("Give a refund reason of 1–300 characters.");
        var known = await db.PaymentAttempts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attemptId, ct) ?? throw new NotFoundException("Payment not found.");
        var online = known.Method == PaymentMethod.Paystack;
        PaymentTransaction refund;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockOrder(known.OrderId, ct);
            var attempt = await db.PaymentAttempts.SingleAsync(x => x.Id == attemptId, ct);
            if (attempt.Status != PaymentStatus.Verified) throw new BusinessRuleException("Only a verified payment can be refunded.");
            if (await db.PaymentTransactions.AnyAsync(x => x.PaymentAttemptId == attemptId && x.Kind == TransactionKind.Refund && x.State == TransactionState.Pending, ct))
                throw new ConflictException("A refund for this payment is already in progress.");
            var provider = attempt.Method.ToString();
            var reference = online ? $"RFD-{Guid.NewGuid():N}" : TransferReference.Require(request.Simulated, request.TransactionReference, attempt.Id);
            // Recorded before Paystack is called, so a lost answer can be looked up instead of refunding twice.
            refund = new(attemptId, TransactionKind.Refund, TransactionState.Pending, provider, reference, attempt.AmountMinor, attempt.Currency, "test", current.Actor.Name, request.Reason.Trim());
            db.PaymentTransactions.Add(refund);
            db.Audit(current.Actor, "payment.refund_requested", attemptId, "PaymentAttempt", $"{attempt.Reference}; {reference}; {request.Reason.Trim()}");
            if (!online) await db.CompleteRefund(attempt, refund, current.Actor, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        if (online)
        {
            try
            {
                var started = await gateway.StartRefund(known.Reference, refund.ExternalId, known.AmountMinor, ct);
                refund.Accepted(started.Id);
                await db.SaveChangesAsync(ct);
            }
            catch (GatewayException ex) { logger.LogWarning("Refund {RefundId} has no confirmed answer yet: {Reason}", refund.Id, ex.Message); }
            await RefreshRefunds(known.Reference, ct);
        }
        return (await GetById(attemptId, ct))!;
    }

    public async Task RefreshRefunds(string reference, CancellationToken ct)
    {
        var pending = await (from t in db.PaymentTransactions.AsNoTracking()
                             join a in db.PaymentAttempts.AsNoTracking() on t.PaymentAttemptId equals a.Id
                             where a.Reference == reference && a.Method == PaymentMethod.Paystack && t.Kind == TransactionKind.Refund && t.State != TransactionState.Applied
                             select new { t.Id, t.ExternalId, t.CreatedAt, t.State, a.OrderId }).ToListAsync(ct);
        foreach (var item in pending)
        {
            GatewayRefund? found;
            try { found = await gateway.FindRefund(item.ExternalId, ct); }
            catch (GatewayException ex) { logger.LogWarning("Refund {RefundId} could not be checked: {Reason}", item.Id, ex.Message); continue; }
            var state = found?.Status switch
            {
                "processed" => TransactionState.Applied,
                "failed" or "needs-attention" => TransactionState.Failed,
                // Paystack has no such refund, long after we asked for it: the request never arrived.
                null when item.CreatedAt < DateTimeOffset.UtcNow.AddMinutes(-10) => TransactionState.Failed,
                _ => TransactionState.Pending
            };
            if (state == item.State) continue;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.LockOrder(item.OrderId, ct);
            var refund = await db.PaymentTransactions.SingleAsync(x => x.Id == item.Id, ct);
            await db.Entry(refund).ReloadAsync(ct);
            if (refund.State != TransactionState.Applied)
            {
                var attempt = await db.PaymentAttempts.SingleAsync(x => x.Id == refund.PaymentAttemptId, ct);
                await db.Entry(attempt).ReloadAsync(ct);
                if (state == TransactionState.Applied && attempt.Status == PaymentStatus.Verified) await db.CompleteRefund(attempt, refund, current.Actor, ct);
                else refund.Finish(state == TransactionState.Applied ? TransactionState.Mismatch : state, found is null ? "Paystack has no record of this refund." : $"Paystack reports this refund as {found.Status}.");
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        }
    }

    public async Task<IReadOnlyList<ReconciliationItemDto>> Reconciliation(CancellationToken ct)
    {
        var problems = await (from t in db.PaymentTransactions.AsNoTracking()
                              join a in db.PaymentAttempts.AsNoTracking() on t.PaymentAttemptId equals a.Id
                              join o in db.Orders.AsNoTracking() on a.OrderId equals o.Id
                              where (t.State == TransactionState.Mismatch && t.ResolvedBy == null) ||
                                    (t.Kind == TransactionKind.Refund && t.State == TransactionState.Failed && a.Status == PaymentStatus.Verified && t.ResolvedBy == null)
                              select new ReconciliationItemDto(t.State == TransactionState.Mismatch ? "Mismatch" : "RefundProblem", a.Id, t.Id, a.Reference, o.OrderNumber,
                                  o.Status.ToString(), a.Method.ToString(), t.AmountMinor, t.Detail ?? "", t.CreatedAt)).Take(200).ToListAsync(ct);
        // Money held for an order that will not be served, or paid twice.
        var due = await (from a in db.PaymentAttempts.AsNoTracking()
                         join o in db.Orders.AsNoTracking() on a.OrderId equals o.Id
                         let duplicate = db.PaymentAttempts.Any(x => x.OrderId == a.OrderId && x.Id != a.Id && x.Status == PaymentStatus.Verified &&
                             (x.VerifiedAt < a.VerifiedAt || (x.VerifiedAt == a.VerifiedAt && x.Id.CompareTo(a.Id) < 0)))
                         where a.Status == PaymentStatus.Verified && (duplicate || o.Status == OrderStatus.Cancelled || o.Status == OrderStatus.Expired || o.Status == OrderStatus.Refunded)
                         select new ReconciliationItemDto("RefundDue", a.Id, null, a.Reference, o.OrderNumber, o.Status.ToString(), a.Method.ToString(), a.AmountMinor,
                             duplicate ? "The customer paid this order more than once." : "Payment was received but the order is not going ahead.", a.VerifiedAt ?? a.UpdatedAt)).Take(200).ToListAsync(ct);
        return problems.Concat(due).OrderBy(x => x.Since).ToList();
    }

    public async Task Resolve(Guid transactionId, string note, CancellationToken ct)
    {
        var item = await db.PaymentTransactions.SingleOrDefaultAsync(x => x.Id == transactionId, ct) ?? throw new NotFoundException("Transaction not found.");
        if (item.State is not (TransactionState.Mismatch or TransactionState.Failed)) throw new BusinessRuleException("Only mismatches and failed refunds need resolving.");
        item.Resolve(current.Actor.Name, note);
        db.Audit(current.Actor, "payment.reconciled", item.PaymentAttemptId, "PaymentAttempt", note.Trim());
        await db.SaveChangesAsync(ct);
    }

    public Task<PaymentAttemptDto?> GetById(Guid id, CancellationToken ct) => db.PaymentAttempts.AsNoTracking().Where(x => x.Id == id).Select(Map).SingleOrDefaultAsync(ct);
    public async Task<IReadOnlyList<PaymentAttemptDto>> GetByOrder(Guid orderId, CancellationToken ct) =>
        await db.PaymentAttempts.AsNoTracking().Where(x => x.OrderId == orderId).OrderByDescending(x => x.CreatedAt).Select(Map).ToListAsync(ct);
    public async Task<IReadOnlyList<TransactionDto>> Transactions(Guid attemptId, CancellationToken ct) =>
        await db.PaymentTransactions.AsNoTracking().Where(x => x.PaymentAttemptId == attemptId).OrderBy(x => x.CreatedAt)
            .Select(x => new TransactionDto(x.Id, x.Kind.ToString(), x.State.ToString(), x.Provider, x.ExternalId, x.AmountMinor, x.Currency, x.Environment,
                x.Detail, x.RecordedBy, x.CreatedAt, x.ResolvedBy, x.Resolution)).ToListAsync(ct);

    private static readonly Expression<Func<PaymentAttempt, PaymentAttemptDto>> Map = x => new(x.Id, x.OrderId, x.Reference, x.Method.ToString(), x.Status.ToString(),
        x.AmountMinor, x.Currency, x.CheckoutUrl, x.CreatedAt, x.ExpiresAt, x.VerifiedAt);
    private static string Cut(string value, int length) => value.Length <= length ? value : value[..length];
}

public static class TransferReference
{
    /// <summary>The bank or Mobile Money reference staff read from the restaurant's own records, or an explicit simulation marker.</summary>
    public static string Require(bool simulated, string? reference, Guid attemptId)
    {
        if (simulated)
            return reference is null or "" ? $"SIMULATED-{attemptId:N}" : throw new BusinessRuleException("Enter a transaction reference or choose simulated, not both.");
        var value = new string((reference ?? "").Where(x => !char.IsWhiteSpace(x)).ToArray()).ToUpperInvariant();
        if (value.Length is < 4 or > 100 || value.StartsWith("SIMULATED", StringComparison.Ordinal))
            throw new BusinessRuleException("Enter the transaction reference from the restaurant's own bank or Mobile Money records.");
        return value;
    }
}

public static class PaymentSettlement
{
    /// <summary>
    /// The only code that turns a payment into Verified. The caller holds the order lock and has already established that the money is real.
    /// An order that can no longer be served keeps its status; the payment then appears as a refund due.
    /// </summary>
    public static async Task Settle(this BusinessDbContext db, PaymentAttempt attempt, string provider, string externalId, string environment, Actor actor, CancellationToken ct)
    {
        attempt.MarkVerified(externalId);
        db.PaymentTransactions.Add(new(attempt.Id, TransactionKind.Charge, TransactionState.Applied, provider, externalId, attempt.AmountMinor, attempt.Currency, environment, actor.Name));
        db.Audit(actor, "payment.verified", attempt.Id, "PaymentAttempt", $"{attempt.Reference}; {provider} {externalId}");
        var order = await db.Orders.SingleAsync(x => x.Id == attempt.OrderId, ct);
        if (order.Status is OrderStatus.AwaitingPayment or OrderStatus.PaymentUnderReview)
            await db.Move(order, OrderStatus.Paid, "Payment verified", actor, ct);
    }

    public static async Task CompleteRefund(this BusinessDbContext db, PaymentAttempt attempt, PaymentTransaction refund, Actor actor, CancellationToken ct)
    {
        refund.Finish(TransactionState.Applied, refund.Detail);
        attempt.MarkRefunded();
        db.Audit(actor, "payment.refunded", attempt.Id, "PaymentAttempt", $"{attempt.Reference}; {refund.ExternalId}");
        var order = await db.Orders.SingleAsync(x => x.Id == attempt.OrderId, ct);
        var paidElsewhere = await db.PaymentAttempts.AnyAsync(x => x.OrderId == order.Id && x.Id != attempt.Id && x.Status == PaymentStatus.Verified, ct);
        if (!paidElsewhere && order.Status is (OrderStatus.Paid or OrderStatus.Accepted or OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.OutForDelivery or OrderStatus.Completed))
            await db.Move(order, OrderStatus.Refunded, "Payment refunded", actor, ct);
    }
}
