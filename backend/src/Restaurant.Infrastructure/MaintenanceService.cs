using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class MaintenanceService(BusinessDbContext db, IServiceScopeFactory scopes, IPaymentGateway gateway, IMediaStorage storage, IEventService events,
    IConfiguration config, TimeProvider time, ILogger<MaintenanceService> logger) : IMaintenanceService
{
    private const int Batch = 20, MaxAttempts = 10;

    public async Task<MaintenanceReport> Run(CancellationToken ct) =>
        new(await HandleWebhooks(ct), await CheckPayments(ct), await ExpireOrders(ct), await Notify(ct), await Clean(ct), (await events.NeedingAttention(ct)).Count);

    private async Task<int> Notify(CancellationToken ct)
    {
        var sent = 0;
        try { await InScope<NotificationService>(async x => sent = await x.Run(ct)); }
        catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning("Notifications could not be processed ({Type}).", ex.GetType().Name); }
        return sent;
    }

    private async Task<int> HandleWebhooks(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var handled = 0;
        foreach (var item in await db.WebhookEvents.AsNoTracking().Where(x => x.State == "Pending" && x.NextAttemptAt <= now).OrderBy(x => x.ReceivedAt).Take(Batch).ToListAsync(ct))
        {
            // Claiming pushes the next attempt into the future, so a crash releases the event by itself.
            var retryAt = now.AddMinutes(Math.Min(Math.Pow(2, item.Attempts), 360));
            if (await db.WebhookEvents.Where(x => x.Id == item.Id && x.State == "Pending" && x.Attempts == item.Attempts)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, x => x.Attempts + 1).SetProperty(x => x.NextAttemptAt, retryAt), ct) != 1) continue;
            string? error = null;
            var state = "Processed";
            try
            {
                await InScope<IPaymentService>(payments => item.Type.StartsWith("refund.", StringComparison.Ordinal)
                    ? payments.RefreshRefunds(item.Reference, ct) : payments.Verify(item.Reference, ct));
            }
            catch (NotFoundException) { state = "Ignored"; error = "The reference belongs to no payment here."; }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                error = ex is GatewayException ? ex.Message : ex.GetType().Name;
                state = item.Attempts + 1 >= MaxAttempts ? "Dead" : "Pending";
                logger.LogWarning("Payment notification {EventId} failed: {Reason}", item.Id, error);
            }
            await db.WebhookEvents.Where(x => x.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.State, state).SetProperty(x => x.LastError, error), ct);
            handled++;
        }
        return handled;
    }

    /// <summary>Catches payments and refunds whose notification never arrived.</summary>
    private async Task<int> CheckPayments(CancellationToken ct)
    {
        if (!gateway.IsConfigured) return 0;
        var now = time.GetUtcNow();
        DateTimeOffset before = now.AddMinutes(-5), oldest = now.AddDays(-3);
        var due = await db.PaymentAttempts.AsNoTracking().Where(x => x.Method == PaymentMethod.Paystack && (x.CheckedAt == null ? x.CreatedAt < before : x.CheckedAt < before) &&
                ((x.Status == PaymentStatus.Processing && x.CreatedAt > oldest) ||
                 db.PaymentTransactions.Any(t => t.PaymentAttemptId == x.Id && t.Kind == TransactionKind.Refund && t.State == TransactionState.Pending)))
            .OrderBy(x => x.CheckedAt).Take(Batch).Select(x => new { x.Id, x.Reference, x.Status }).ToListAsync(ct);
        foreach (var item in due)
        {
            await db.PaymentAttempts.Where(x => x.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CheckedAt, now), ct);
            try { await InScope<IPaymentService>(x => item.Status == PaymentStatus.Processing ? x.Verify(item.Reference, ct) : x.RefreshRefunds(item.Reference, ct)); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning("Payment {PaymentId} could not be checked ({Type}).", item.Id, ex.GetType().Name); }
        }
        return due.Count;
    }

    private async Task<int> ExpireOrders(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var expired = 0;
        foreach (var id in await db.Orders.AsNoTracking().Where(x => (x.Status == OrderStatus.AwaitingConfirmation || x.Status == OrderStatus.AwaitingPayment) && x.PaymentDueAt < now)
                     .OrderBy(x => x.PaymentDueAt).Take(Batch).Select(x => x.Id).ToListAsync(ct))
            try
            {
                // Ask Paystack one last time. If it cannot answer, keep the order a little longer rather than expire one that was paid.
                var open = await db.PaymentAttempts.AsNoTracking().Where(x => x.OrderId == id && x.Status == PaymentStatus.Processing).Select(x => x.Reference).ToListAsync(ct);
                foreach (var reference in open)
                    try { await InScope<IPaymentService>(x => x.Verify(reference, ct)); }
                    catch (GatewayException) when (db.Orders.Any(x => x.Id == id && x.PaymentDueAt < now.AddHours(-6))) { /* Waited long enough; a late payment still shows up as a refund due. */ }
                await InScope<BusinessDbContext>(async scoped =>
                {
                    await using var tx = await scoped.Database.BeginTransactionAsync(ct);
                    await scoped.LockOrder(id, ct);
                    var order = await scoped.Orders.SingleAsync(x => x.Id == id, ct);
                    if (order.Status is not (OrderStatus.AwaitingConfirmation or OrderStatus.AwaitingPayment) || order.PaymentDueAt >= now) return;
                    await scoped.Move(order, OrderStatus.Expired, "Payment was not received in time", Actor.System, ct);
                    foreach (var attempt in await scoped.PaymentAttempts.Where(x => x.OrderId == id && x.Status == PaymentStatus.Pending).ToListAsync(ct)) attempt.MarkCancelled();
                    await scoped.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    expired++;
                });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning("Order {OrderId} could not be expired yet ({Type}).", id, ex.GetType().Name); }
        return expired;
    }

    private async Task<int> Clean(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        DateTimeOffset Days(string name, int fallback) => now.AddDays(-Math.Max(1, config.GetValue("Retention:" + name, fallback)));
        DateTimeOffset receipts = Days("ReceiptDays", 90), messages = Days("ConversationDays", 180), oldEvents = Days("EventDays", 30), recent = now.AddHours(-1);
        var cleaned = 0;
        // Receipts of decided payments after the retention period, and menu photos nothing uses any more.
        var files = await db.MediaAssets.Where(m => m.DeletedAt == null &&
                (m.Kind == MediaKind.Receipt
                    ? m.CreatedAt < receipts && !db.PaymentEvidences.Any(e => e.MediaAssetId == m.Id && db.PaymentReviews.Any(r => r.PaymentAttemptId == e.PaymentAttemptId && r.Approved == null))
                    : m.CreatedAt < recent && !db.MenuItems.Any(x => x.ImageAssetId == m.Id)))
            .OrderBy(x => x.CreatedAt).Take(Batch).ToListAsync(ct);
        foreach (var file in files)
            try
            {
                await storage.Delete(file.PublicId, file.DeliveryType, ct);
                file.MarkDeleted();
                db.Audit(Actor.System, "media.deleted", file.Id, "MediaAsset", file.Kind.ToString());
                await db.SaveChangesAsync(ct);
                cleaned++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Stored image {AssetId} could not be deleted ({Type}).", file.Id, ex.GetType().Name);
                break; // Storage is unavailable or not configured; try the rest next time.
            }
        cleaned += await db.ConversationMessages.Where(x => x.Timestamp < messages).ExecuteDeleteAsync(ct);
        cleaned += await db.WebhookEvents.Where(x => x.ReceivedAt < oldEvents && x.State != "Pending" && x.State != "Dead").ExecuteDeleteAsync(ct);
        cleaned += await db.MetaWebhookEvents.Where(x => x.ReceivedAt < oldEvents && x.State != "Pending" && x.State != "Claimed").ExecuteDeleteAsync(ct);
        cleaned += await db.OutboxEvents.Where(x => x.ProcessedAt != null && x.CreatedAt < oldEvents).ExecuteDeleteAsync(ct);
        cleaned += await db.NotificationDeliveries.Where(x => x.CreatedAt < oldEvents && (x.State == DeliveryState.Sent || x.State == DeliveryState.Skipped)).ExecuteDeleteAsync(ct);
        cleaned += await db.StaffSessions.Where(x => x.ExpiresAt < oldEvents).ExecuteDeleteAsync(ct);
        return cleaned;
    }

    /// <summary>Each item gets a fresh context, so one failure cannot leak half-made changes into the next.</summary>
    private async Task InScope<T>(Func<T, Task> work) where T : notnull
    {
        using var scope = scopes.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<T>());
    }
}
