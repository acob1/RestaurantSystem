using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class ConversationService(BusinessDbContext db, ICurrentActor current) : IConversationService
{
    public async Task<ConversationSessionDto> GetOrCreateSession(Guid customerId, CancellationToken ct)
    {
        await using var tx = await db.LockCustomer(customerId, ct);
        var session = await db.ConversationSessions.Where(x => x.CustomerId == customerId && x.State != ConversationState.Closed)
            .OrderByDescending(x => x.LastMessageAt).FirstOrDefaultAsync(ct);
        if (session is null) db.ConversationSessions.Add(session = new ConversationSession(customerId));
        // Nobody is left talking to silence: a chat that went quiet for a day returns to the assistant.
        else if (session.State == ConversationState.Idle || (session.State == ConversationState.HandedOff && session.LastMessageAt < DateTimeOffset.UtcNow.AddHours(-24))) session.Resume();
        else session.Touch();
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationSessionDto?> Latest(Guid customerId, CancellationToken ct) =>
        await db.ConversationSessions.AsNoTracking().Where(x => x.CustomerId == customerId).OrderByDescending(x => x.LastMessageAt).FirstOrDefaultAsync(ct) is { } session ? ToDto(session) : null;

    public async Task<IReadOnlyList<HandoffDto>> Handoffs(CancellationToken ct) =>
        await (from s in db.ConversationSessions.AsNoTracking()
               join c in db.Customers.AsNoTracking() on s.CustomerId equals c.Id
               where s.State == ConversationState.HandedOff
               orderby s.LastMessageAt
               select new HandoffDto(s.Id, c.Id, c.Name ?? c.WhatsAppId, s.HandoffReason ?? "", s.LastMessageAt,
                   db.ConversationMessages.Where(m => m.SessionId == s.Id && m.Direction == MessageDirection.Inbound).OrderByDescending(m => m.Timestamp).Select(m => m.Content).FirstOrDefault()))
            .Take(100).ToListAsync(ct);

    public async Task<ConversationSessionDto> HandOff(Guid sessionId, string reason, CancellationToken ct)
    {
        var session = await Find(sessionId, ct);
        if (session.State != ConversationState.HandedOff)
        {
            session.HandOff(reason);
            db.OutboxEvents.Add(new OutboxEvent("conversation.handoff", null, session.CustomerId, reason));
            db.Audit(current.Actor, "conversation.handoff", sessionId, "ConversationSession");
            await db.SaveChangesAsync(ct);
        }
        return ToDto(session);
    }

    public async Task<ConversationSessionDto> Resolve(Guid sessionId, CancellationToken ct)
    {
        var session = await Find(sessionId, ct);
        if (session.State != ConversationState.HandedOff) throw new ConflictException("This chat is not waiting for staff.");
        session.Resume();
        db.Audit(current.Actor, "conversation.resolved", sessionId, "ConversationSession");
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationMessageDto> Reply(Guid sessionId, string text, CancellationToken ct)
    {
        var session = await Find(sessionId, ct);
        if (session.State != ConversationState.HandedOff) throw new ConflictException("Take over the chat before replying.");
        if (string.IsNullOrWhiteSpace(text) || text.Length > 1000) throw new BusinessRuleException("A reply must contain 1–1000 characters.");
        var message = new ConversationMessage(sessionId, MessageDirection.Outbound, text.Trim(), "staff_reply");
        db.ConversationMessages.Add(message);
        db.NotificationDeliveries.Add(new NotificationDelivery(null, session.CustomerId, DeliveryAudience.Customer, "staff.reply", text.Trim()));
        session.Touch();
        db.Audit(current.Actor, "conversation.reply", sessionId, "ConversationSession");
        await db.SaveChangesAsync(ct);
        return Map.Compile()(message);
    }

    public async Task<IReadOnlyList<ConversationMessageDto>> GetMessages(Guid sessionId, int limit, CancellationToken ct) =>
        (await db.ConversationMessages.AsNoTracking().Where(x => x.SessionId == sessionId).OrderByDescending(x => x.Timestamp).Take(limit).Select(Map).ToListAsync(ct)).AsEnumerable().Reverse().ToList();

    private async Task<ConversationSession> Find(Guid id, CancellationToken ct) =>
        await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Conversation not found.");
    private static readonly Expression<Func<ConversationMessage, ConversationMessageDto>> Map = x => new(x.Id, x.Direction.ToString(), x.Content, x.Intent, x.Timestamp);
    private static ConversationSessionDto ToDto(ConversationSession s) => new(s.Id, s.CustomerId, s.State.ToString(), s.ActiveOrderId, s.StartedAt, s.LastMessageAt);
}
