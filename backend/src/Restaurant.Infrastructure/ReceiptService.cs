using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class ReceiptService(BusinessDbContext db, IMediaStorage storage, ICurrentActor current, TimeProvider time, ILogger<ReceiptService> logger) : IReceiptService
{
    private const int MaxReceiptsPerPayment = 5;
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(5);

    public async Task<PaymentEvidenceDto> Submit(Guid attemptId, byte[] image, CancellationToken ct)
    {
        var file = ImageFile.Read(image);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var orderId = await db.PaymentAttempts.Where(x => x.Id == attemptId).Select(x => (Guid?)x.OrderId).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Payment not found.");
        await db.LockOrder(orderId, ct);
        var attempt = await db.PaymentAttempts.SingleAsync(x => x.Id == attemptId, ct);
        if (attempt.Method == PaymentMethod.Paystack) throw new BusinessRuleException("Paystack payments are confirmed automatically and need no receipt.");
        var order = await db.Orders.SingleAsync(x => x.Id == orderId, ct);
        if (!attempt.IsOpen || order.Status is not (OrderStatus.AwaitingPayment or OrderStatus.PaymentUnderReview))
            throw new BusinessRuleException("This payment is no longer waiting for a receipt.");
        var sent = await (from e in db.PaymentEvidences join m in db.MediaAssets on e.MediaAssetId equals m.Id where e.PaymentAttemptId == attemptId select new { Evidence = e, m.Sha256 }).ToListAsync(ct);
        if (sent.FirstOrDefault(x => x.Sha256 == file.Sha256) is { } repeat) return new(repeat.Evidence.Id, attemptId, repeat.Evidence.UploadedAt, true);
        if (sent.Count >= MaxReceiptsPerPayment) throw new BusinessRuleException("Enough receipts were already sent for this payment. Staff will review them.");

        var stored = await storage.StoreReceipt(file.Bytes, file.Format, ct);
        try
        {
            var asset = new MediaAsset(MediaKind.Receipt, stored.PublicId, stored.AssetId, stored.DeliveryType, file.Format, file.Bytes.Length, file.Sha256, null);
            var evidence = new PaymentEvidence(attemptId, asset.Id);
            db.MediaAssets.Add(asset);
            db.PaymentEvidences.Add(evidence);
            var review = await db.PaymentReviews.SingleOrDefaultAsync(x => x.PaymentAttemptId == attemptId && x.Approved == null, ct);
            if (review is null) db.PaymentReviews.Add(new PaymentReview(attemptId, evidence.Id)); else review.Attach(evidence.Id);
            if (order.Status == OrderStatus.AwaitingPayment) await db.Move(order, OrderStatus.PaymentUnderReview, "Receipt received", current.Actor, ct);
            db.Audit(current.Actor, "receipt.uploaded", evidence.Id, "PaymentEvidence", $"{attempt.Reference}; {file.Format}; {file.Bytes.Length} bytes");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(evidence.Id, attemptId, evidence.UploadedAt, false);
        }
        catch
        {
            try { await storage.Delete(stored.PublicId, stored.DeliveryType, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning("An unused receipt upload could not be deleted ({Type}).", ex.GetType().Name); }
            throw;
        }
    }

    public async Task<Page<PaymentReviewDto>> Reviews(bool pending, int page, int pageSize, CancellationToken ct)
    {
        var query = db.PaymentReviews.AsNoTracking().Where(x => (x.Approved == null) == pending);
        var total = await query.CountAsync(ct);
        // Oldest waiting payments first; most recent decisions first.
        var ids = await (pending ? query.OrderBy(x => x.CreatedAt) : query.OrderByDescending(x => x.ReviewedAt)).Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.Id).ToListAsync(ct);
        var loaded = (await Load(ids, ct)).ToDictionary(x => x.Id);
        return new(ids.Select(x => loaded[x]).ToList(), page, pageSize, total);
    }

    public async Task<PaymentReviewDto?> Review(Guid reviewId, CancellationToken ct) => (await Load([reviewId], ct)).SingleOrDefault();

    private async Task<List<PaymentReviewDto>> Load(List<Guid> ids, CancellationToken ct)
    {
        var rows = await (from r in db.PaymentReviews.AsNoTracking()
                          join a in db.PaymentAttempts.AsNoTracking() on r.PaymentAttemptId equals a.Id
                          join o in db.Orders.AsNoTracking() on a.OrderId equals o.Id
                          join c in db.Customers.AsNoTracking() on o.CustomerId equals c.Id
                          where ids.Contains(r.Id)
                          select new { r, a, o.OrderNumber, o.Status, Customer = c.Name ?? c.WhatsAppId }).ToListAsync(ct);
        var attempts = rows.Select(x => x.a.Id).ToList();
        var receipts = await (from e in db.PaymentEvidences.AsNoTracking()
                              join m in db.MediaAssets.AsNoTracking() on e.MediaAssetId equals m.Id
                              where attempts.Contains(e.PaymentAttemptId)
                              orderby e.UploadedAt
                              select new { e.PaymentAttemptId, Dto = new ReceiptDto(e.Id, e.UploadedAt, m.Format, m.Bytes,
                                  db.PaymentEvidences.Any(x => x.PaymentAttemptId != e.PaymentAttemptId && db.MediaAssets.Any(y => y.Id == x.MediaAssetId && y.Sha256 == m.Sha256)),
                                  m.DeletedAt != null, e.OcrTransactionRef, e.OcrAmountMinor) }).ToListAsync(ct);
        return rows.Select(x => new PaymentReviewDto(x.r.Id, x.a.Id, x.a.Reference, x.a.OrderId, x.OrderNumber, x.Status.ToString(), x.Customer, x.a.AmountMinor, x.a.Currency,
            x.a.Method.ToString(), x.a.Status.ToString(), x.r.Approved, x.r.ReviewedBy, x.r.Notes, x.r.CreatedAt, x.r.ReviewedAt,
            receipts.Where(y => y.PaymentAttemptId == x.a.Id).Select(y => y.Dto).ToList())).ToList();
    }

    public async Task<PaymentReviewDto> Decide(Guid reviewId, ReviewPaymentRequest request, CancellationToken ct)
    {
        if (request.Notes?.Length > 1000) throw new BusinessRuleException("Notes must be at most 1000 characters.");
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var orderId = await (from r in db.PaymentReviews join a in db.PaymentAttempts on r.PaymentAttemptId equals a.Id where r.Id == reviewId select (Guid?)a.OrderId).SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException("Review not found.");
            await db.LockOrder(orderId, ct);
            var review = await db.PaymentReviews.SingleAsync(x => x.Id == reviewId, ct);
            if (review.Approved is not null) throw new ConflictException("This payment was already reviewed.");
            var attempt = await db.PaymentAttempts.SingleAsync(x => x.Id == review.PaymentAttemptId, ct);
            if (request.Approved)
            {
                var reference = TransferReference.Require(request.Simulated, request.TransactionReference, attempt.Id);
                if (!request.Simulated && request.ReceivedAmountMinor != attempt.AmountMinor)
                    throw new BusinessRuleException("The amount received must match the order total exactly. Reject the payment or contact the customer.");
                if (await db.PaymentTransactions.AnyAsync(x => x.Provider == attempt.Method.ToString() && x.Kind == TransactionKind.Charge && x.ExternalId == reference, ct))
                    throw new ConflictException("That transaction reference already settled another payment.");
                review.Approve(current.Actor.Name, request.Notes);
                await db.Settle(attempt, attempt.Method.ToString(), reference, request.Simulated ? "simulated" : "manual", current.Actor, ct);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.Notes)) throw new BusinessRuleException("Say why the payment was rejected so the customer can fix it.");
                review.Reject(current.Actor.Name, request.Notes.Trim());
                if (attempt.IsOpen) attempt.MarkFailed(request.Notes.Trim().Length > 500 ? request.Notes.Trim()[..500] : request.Notes.Trim());
                db.Audit(current.Actor, "payment.rejected", attempt.Id, "PaymentAttempt", attempt.Reference);
                var order = await db.Orders.SingleAsync(x => x.Id == orderId, ct);
                if (order.Status == OrderStatus.PaymentUnderReview)
                {
                    await db.Move(order, OrderStatus.AwaitingPayment, request.Notes.Trim().Length > 500 ? request.Notes.Trim()[..500] : request.Notes.Trim(), current.Actor, ct);
                    // The customer gets a fresh window to pay again.
                    order.SetPaymentDue(time.GetUtcNow().AddMinutes((await db.CurrentSettings(ct)).PaymentWindowMinutes));
                }
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        return (await Review(reviewId, ct))!;
    }

    public async Task<ReceiptAccessDto> Access(Guid evidenceId, CancellationToken ct)
    {
        var asset = await Find(evidenceId, ct);
        if (asset.DeletedAt is not null) throw new NotFoundException("This receipt image was deleted.");
        var expires = time.GetUtcNow() + LinkLifetime;
        var url = storage.CreateReceiptLink(asset.PublicId, asset.Format, asset.DeliveryType, expires);
        db.Audit(current.Actor, "receipt.viewed", evidenceId, "PaymentEvidence");
        await db.SaveChangesAsync(ct);
        return new(url, expires);
    }

    public async Task Delete(Guid evidenceId, CancellationToken ct)
    {
        var asset = await Find(evidenceId, ct);
        if (asset.DeletedAt is not null) return;
        if (await db.PaymentEvidences.AnyAsync(e => e.Id == evidenceId && db.PaymentReviews.Any(r => r.PaymentAttemptId == e.PaymentAttemptId && r.Approved == null), ct))
            throw new BusinessRuleException("Review this payment before deleting its receipt.");
        await storage.Delete(asset.PublicId, asset.DeliveryType, ct);
        asset.MarkDeleted();
        db.Audit(current.Actor, "receipt.deleted", evidenceId, "PaymentEvidence");
        await db.SaveChangesAsync(ct);
    }

    private async Task<MediaAsset> Find(Guid evidenceId, CancellationToken ct) =>
        await (from e in db.PaymentEvidences join m in db.MediaAssets on e.MediaAssetId equals m.Id where e.Id == evidenceId select m).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Receipt not found.");
}
