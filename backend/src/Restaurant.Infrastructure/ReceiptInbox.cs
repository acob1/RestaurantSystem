using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

/// <summary>Turns a WhatsApp photo into a payment receipt for the sender's open manual payment.</summary>
public sealed class ReceiptInbox(BusinessDbContext db, IWhatsAppMedia media, IReceiptService receipts, ILogger<ReceiptInbox> logger)
{
    public const string Received = "Received", AlreadyReceived = "AlreadyReceived", NoPendingPayment = "NoPendingPayment", Rejected = "Rejected", Unavailable = "Unavailable";

    public async Task<string> Receive(string whatsAppId, string mediaId, CancellationToken ct)
    {
        var attemptId = await (from a in db.PaymentAttempts
                               join o in db.Orders on a.OrderId equals o.Id
                               join c in db.Customers on o.CustomerId equals c.Id
                               where c.WhatsAppId == whatsAppId && a.Status == PaymentStatus.Pending && a.Method != PaymentMethod.Paystack &&
                                     (o.Status == OrderStatus.AwaitingPayment || o.Status == OrderStatus.PaymentUnderReview)
                               orderby a.CreatedAt descending
                               select (Guid?)a.Id).FirstOrDefaultAsync(ct);
        if (attemptId is null) return NoPendingPayment;
        try { return (await receipts.Submit(attemptId.Value, await media.Download(mediaId, ct), ct)).AlreadyReceived ? AlreadyReceived : Received; }
        catch (BusinessRuleException ex) { logger.LogInformation("A WhatsApp receipt was refused: {Reason}", ex.Message); return Rejected; }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning("A WhatsApp receipt could not be fetched ({Type}).", ex.GetType().Name);
            db.ChangeTracker.Clear();
            return Unavailable;
        }
    }
}
