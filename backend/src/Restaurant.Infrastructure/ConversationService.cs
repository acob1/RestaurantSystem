using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class ConversationService(BusinessDbContext db) : IConversationService
{
    public async Task<ConversationSessionDto> GetOrCreateSession(Guid customerId, CancellationToken ct)
    {
        // Try to find an active or idle session
        var session = await db.ConversationSessions
            .Where(x => x.CustomerId == customerId && (x.State == ConversationState.Active || x.State == ConversationState.Idle))
            .OrderByDescending(x => x.LastMessageAt)
            .FirstOrDefaultAsync(ct);

        if (session is not null)
        {
            if (session.State == ConversationState.Idle)
            {
                session.Resume();
                await db.SaveChangesAsync(ct);
            }
            return ToDto(session);
        }

        // Create new session
        session = new ConversationSession(customerId);
        db.ConversationSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationSessionDto?> GetActiveSession(Guid customerId, CancellationToken ct)
    {
        var session = await db.ConversationSessions.AsNoTracking()
            .Where(x => x.CustomerId == customerId && x.State == ConversationState.Active)
            .OrderByDescending(x => x.LastMessageAt)
            .FirstOrDefaultAsync(ct);
        return session is null ? null : ToDto(session);
    }

    public async Task<ConversationSessionDto> UpdateIntent(Guid sessionId, string? intent, CancellationToken ct)
    {
        var session = await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == sessionId, ct)
            ?? throw new NotFoundException("Session not found.");
        session.UpdateIntent(intent);
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationSessionDto> LinkCart(Guid sessionId, Guid cartId, CancellationToken ct)
    {
        var session = await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == sessionId, ct)
            ?? throw new NotFoundException("Session not found.");
        session.LinkCart(cartId);
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationSessionDto> LinkOrder(Guid sessionId, Guid orderId, CancellationToken ct)
    {
        var session = await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == sessionId, ct)
            ?? throw new NotFoundException("Session not found.");
        session.LinkOrder(orderId);
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationSessionDto> HandOff(Guid sessionId, string reason, CancellationToken ct)
    {
        var session = await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == sessionId, ct)
            ?? throw new NotFoundException("Session not found.");
        session.HandOff(reason);
        await db.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task<ConversationMessageDto> AddMessage(Guid sessionId, string direction, string content, string? intent, string? externalId, CancellationToken ct)
    {
        var dir = Parse.Name<MessageDirection>(direction, "direction");
        var message = new ConversationMessage(sessionId, dir, content, intent, externalId);
        db.ConversationMessages.Add(message);

        // Update session last message time
        var session = await db.ConversationSessions.SingleOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is not null)
        {
            session.UpdateIntent(intent);
        }

        await db.SaveChangesAsync(ct);
        return new ConversationMessageDto(message.Id, message.Direction.ToString(), message.Content, message.Intent, message.Timestamp);
    }

    public async Task<IReadOnlyList<ConversationMessageDto>> GetMessages(Guid sessionId, int limit, CancellationToken ct)
    {
        return await db.ConversationMessages.AsNoTracking()
            .Where(x => x.SessionId == sessionId)
            .OrderByDescending(x => x.Timestamp)
            .Take(limit)
            .Select(x => new ConversationMessageDto(x.Id, x.Direction.ToString(), x.Content, x.Intent, x.Timestamp))
            .ToListAsync(ct);
    }

    private static ConversationSessionDto ToDto(ConversationSession s) => new(
        s.Id, s.CustomerId, s.State.ToString(), s.CurrentIntent, s.ActiveCartId, s.ActiveOrderId, s.StartedAt, s.LastMessageAt
    );
}
