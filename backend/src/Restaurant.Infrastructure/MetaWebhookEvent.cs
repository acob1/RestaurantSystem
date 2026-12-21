namespace Restaurant.Infrastructure;

// A test-mode inbox record.
public sealed class MetaWebhookEvent
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string MessageId { get; private set; } = "";
    public string PhoneNumberId { get; private set; } = "";
    public string SenderWaId { get; private set; } = "";
    public string Text { get; private set; } = "";
    public DateTimeOffset ReceivedAt { get; private set; } = DateTimeOffset.UtcNow;
    public string State { get; private set; } = "Pending";

    /// <summary>Set for photos. The backend downloads them as payment receipts; the bytes never travel through n8n.</summary>
    public string? MediaId { get; private set; }
    public string? MediaOutcome { get; private set; }

    private MetaWebhookEvent() { }

    public MetaWebhookEvent(string messageId, string phoneNumberId, string senderWaId, string text, string? mediaId = null)
    {
        MessageId = messageId;
        PhoneNumberId = phoneNumberId;
        SenderWaId = senderWaId;
        Text = text;
        MediaId = mediaId;
    }
}
