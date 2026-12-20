namespace Restaurant.Application;

public sealed record ConversationSessionDto(
    Guid Id,
    Guid CustomerId,
    string State,
    string? CurrentIntent,
    Guid? ActiveCartId,
    Guid? ActiveOrderId,
    DateTimeOffset StartedAt,
    DateTimeOffset LastMessageAt
);

public sealed record ConversationMessageDto(Guid Id, string Direction, string Content, string? Intent, DateTimeOffset Timestamp);

public interface IConversationService
{
    Task<ConversationSessionDto> GetOrCreateSession(Guid customerId, CancellationToken ct);
    Task<ConversationSessionDto?> GetActiveSession(Guid customerId, CancellationToken ct);
    Task<ConversationSessionDto> UpdateIntent(Guid sessionId, string? intent, CancellationToken ct);
    Task<ConversationSessionDto> LinkCart(Guid sessionId, Guid cartId, CancellationToken ct);
    Task<ConversationSessionDto> LinkOrder(Guid sessionId, Guid orderId, CancellationToken ct);
    Task<ConversationSessionDto> HandOff(Guid sessionId, string reason, CancellationToken ct);
    Task<ConversationMessageDto> AddMessage(Guid sessionId, string direction, string content, string? intent, string? externalId, CancellationToken ct);
    Task<IReadOnlyList<ConversationMessageDto>> GetMessages(Guid sessionId, int limit, CancellationToken ct);
}
