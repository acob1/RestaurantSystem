namespace Restaurant.Domain;

public enum ConversationState { Active, Idle, HandedOff, Closed }

public sealed class ConversationSession
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CustomerId { get; private set; }
    public ConversationState State { get; private set; } = ConversationState.Active;
    public string? CurrentIntent { get; private set; }
    public Guid? ActiveCartId { get; private set; }
    public Guid? ActiveOrderId { get; private set; }
    public DateTimeOffset StartedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastMessageAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; private set; }
    public string? HandoffReason { get; private set; }
    private ConversationSession() { }
    public ConversationSession(Guid customerId)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer is required.");
        CustomerId = customerId;
    }
    public void UpdateIntent(string? intent) { CurrentIntent = intent; LastMessageAt = DateTimeOffset.UtcNow; }
    public void LinkCart(Guid cartId) { ActiveCartId = cartId; }
    public void LinkOrder(Guid orderId) { ActiveOrderId = orderId; ActiveCartId = null; }
    public void HandOff(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) throw new BusinessRuleException("A handoff reason of 1–500 characters is required.");
        if (State == ConversationState.Closed) throw new BusinessRuleException("This conversation is closed.");
        State = ConversationState.HandedOff; HandoffReason = reason; LastMessageAt = DateTimeOffset.UtcNow;
    }
    public void Touch() => LastMessageAt = DateTimeOffset.UtcNow;
    public void Resume() { State = ConversationState.Active; HandoffReason = null; LastMessageAt = DateTimeOffset.UtcNow; }
    public void Close() { State = ConversationState.Closed; EndedAt = DateTimeOffset.UtcNow; }
    public void MarkIdle() { State = ConversationState.Idle; }
}

public enum MessageDirection { Inbound, Outbound }

public sealed class ConversationMessage
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid SessionId { get; private set; }
    public MessageDirection Direction { get; private set; }
    public string Content { get; private set; } = "";
    public string? Intent { get; private set; }
    public string? ExternalMessageId { get; private set; }
    public DateTimeOffset Timestamp { get; private set; } = DateTimeOffset.UtcNow;
    private ConversationMessage() { }
    public ConversationMessage(Guid sessionId, MessageDirection direction, string content, string? intent = null, string? externalId = null)
    {
        if (sessionId == Guid.Empty) throw new ArgumentException("Session is required.");
        if (string.IsNullOrWhiteSpace(content) || content.Length > 4000) throw new ArgumentException("Content invalid.");
        SessionId = sessionId; Direction = direction; Content = content; Intent = intent; ExternalMessageId = externalId;
    }
}
