using System.ComponentModel.DataAnnotations;

namespace Restaurant.Application;

public sealed record ConversationSessionDto(Guid Id, Guid CustomerId, string State, Guid? ActiveOrderId, DateTimeOffset StartedAt, DateTimeOffset LastMessageAt);
public sealed record ConversationMessageDto(Guid Id, string Direction, string Content, string? Intent, DateTimeOffset Timestamp);
public sealed record HandoffDto(Guid SessionId, Guid CustomerId, string Customer, string Reason, DateTimeOffset LastMessageAt, string? LastMessage);
public sealed record HandoffRequest([Required] string Reason);
public sealed record StaffReplyRequest([Required] string Text);

public interface IConversationService
{
    Task<ConversationSessionDto> GetOrCreateSession(Guid customerId, CancellationToken ct);
    Task<ConversationSessionDto?> Latest(Guid customerId, CancellationToken ct);
    Task<IReadOnlyList<HandoffDto>> Handoffs(CancellationToken ct);
    Task<ConversationSessionDto> HandOff(Guid sessionId, string reason, CancellationToken ct);
    /// <summary>Returns the chat to the assistant.</summary>
    Task<ConversationSessionDto> Resolve(Guid sessionId, CancellationToken ct);
    Task<ConversationMessageDto> Reply(Guid sessionId, string text, CancellationToken ct);
    Task<IReadOnlyList<ConversationMessageDto>> GetMessages(Guid sessionId, int limit, CancellationToken ct);
}

// ---- Assistant: the only doorway between the AI conversation and the restaurant ----
public sealed record AssistantContextRequest([Required] string WhatsAppId, [Required] string MessageId, [Required] string Text);
/// <summary>When Reply is set it is final and the AI must not be called. When Silent is set nothing may be sent.</summary>
public sealed record AssistantContext(Guid SessionId, bool Silent, string? Reply, IReadOnlyList<AssistantLine> History, string Situation, IReadOnlyList<string> Menu);
public sealed record AssistantLine(string Role, string Content);
/// <summary>What the AI thinks the customer wants. It is a suggestion: names are matched to the live menu and every price comes from the database.</summary>
public sealed record AssistantTurnRequest(Guid SessionId, [Required] string MessageId, string? Intent, AssistantItem[]? Items,
    string? Address, string? Landmark, string? PaymentMethod, string? Reply);
public sealed record AssistantItem(string? Name, int? Quantity, string? Size, string[]? Extras, string? Instructions);
public sealed record AssistantReply(bool Silent, string Intent, string? Reply);

public interface IAssistantService
{
    Task<AssistantContext> Context(AssistantContextRequest request, CancellationToken ct);
    Task<AssistantReply> Turn(AssistantTurnRequest request, CancellationToken ct);
}
