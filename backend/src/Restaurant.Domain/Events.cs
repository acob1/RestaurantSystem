namespace Restaurant.Domain;

/// <summary>A fact saved in the same transaction as the change it describes, so no announcement is lost or invented.</summary>
public sealed class OutboxEvent
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Type { get; private set; } = "";
    public Guid? OrderId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public string? Detail { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; private set; }
    private OutboxEvent() { }
    public OutboxEvent(string type, Guid? orderId, Guid? customerId, string? detail = null) { Type = type; OrderId = orderId; CustomerId = customerId; Detail = detail; }
    public void MarkProcessed() => ProcessedAt = DateTimeOffset.UtcNow;
}

public enum DeliveryAudience { Customer, Staff }
/// <summary>
/// Uncertain means the message may or may not have reached WhatsApp. Only a person may send it again, because WhatsApp sends are not repeatable.
/// </summary>
public enum DeliveryState { Pending, Sending, Sent, Uncertain, Dead, Skipped }

public sealed class NotificationDelivery
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? EventId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public DeliveryAudience Audience { get; private set; }
    public string Topic { get; private set; } = "";
    public string Text { get; private set; } = "";
    public DeliveryState State { get; private set; } = DeliveryState.Pending;
    public int Attempts { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset NextAttemptAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; private set; }
    public string? ExternalMessageId { get; private set; }
    public string? LastError { get; private set; }
    private NotificationDelivery() { }
    public NotificationDelivery(Guid? eventId, Guid? customerId, DeliveryAudience audience, string topic, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2000) throw new ArgumentException("A message must contain 1–2000 characters.");
        EventId = eventId; CustomerId = customerId; Audience = audience; Topic = topic; Text = text;
    }
}
