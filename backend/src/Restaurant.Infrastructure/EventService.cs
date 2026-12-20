using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class EventService(BusinessDbContext db, ICurrentActor current) : IEventService
{
    public async Task<IReadOnlyList<EventDto>> NeedingAttention(CancellationToken ct)
    {
        var stuck = DateTimeOffset.UtcNow.AddMinutes(-5);
        var notifications = await db.NotificationDeliveries.AsNoTracking().Where(x => x.State == DeliveryState.Uncertain || x.State == DeliveryState.Dead).OrderBy(x => x.CreatedAt).Take(100)
            .Select(x => new EventDto(x.Id, "notification", x.Topic, x.State.ToString(), x.Attempts, x.LastError, x.CreatedAt)).ToListAsync(ct);
        var webhooks = await db.WebhookEvents.AsNoTracking().Where(x => x.State == "Dead").OrderBy(x => x.ReceivedAt).Take(100)
            .Select(x => new EventDto(x.Id, "payment", x.Type, x.State, x.Attempts, x.LastError, x.ReceivedAt)).ToListAsync(ct);
        var messages = await db.MetaWebhookEvents.AsNoTracking().Where(x => x.State == "Unknown" || x.State == "Failed" || (x.State == "Claimed" && x.ReceivedAt < stuck)).OrderBy(x => x.ReceivedAt).Take(100)
            .Select(x => new EventDto(x.Id, "whatsapp", "message", x.State, 1, x.State == "Failed" ? "The reply was not sent." : "The reply may or may not have been sent.", x.ReceivedAt)).ToListAsync(ct);
        return [.. notifications, .. webhooks, .. messages];
    }

    public async Task Retry(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var stuck = DateTimeOffset.UtcNow.AddMinutes(-5);
        var changed = await db.NotificationDeliveries.Where(x => x.Id == id && (x.State == DeliveryState.Uncertain || x.State == DeliveryState.Dead))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, DeliveryState.Pending).SetProperty(x => x.Attempts, 0).SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow), ct)
            + await db.WebhookEvents.Where(x => x.Id == id && x.State == "Dead")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, "Pending").SetProperty(x => x.Attempts, 0).SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow), ct)
            + await db.MetaWebhookEvents.Where(x => x.Id == id && (x.State == "Unknown" || x.State == "Failed" || (x.State == "Claimed" && x.ReceivedAt < stuck)))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, "Pending"), ct);
        if (changed == 0) throw new NotFoundException("No failed or uncertain event has that id.");
        db.Audit(current.Actor, "event.retried", id, "Event");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
