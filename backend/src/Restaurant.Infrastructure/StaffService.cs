using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class StaffService(BusinessDbContext db, ICurrentActor current) : IStaffService
{
    public const int MinimumPasswordLength = 12;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private static readonly PasswordHasher<StaffUser> Hasher = new();
    // Verified for unknown accounts so response time does not reveal whether an email exists.
    private static readonly string DummyHash = Hasher.HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<LoginResult?> Login(LoginRequest request, CancellationToken ct)
    {
        var email = StaffUser.NormalizeEmail(request.Email);
        var now = DateTimeOffset.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Row lock: parallel guesses cannot race past the failed-login counter.
        var user = await db.StaffUsers.FromSql($"""SELECT * FROM "StaffUsers" WHERE "Email" = {email} FOR UPDATE""")
            .SingleOrDefaultAsync(ct);
        var verified = Hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash, request.Password);
        if (user is null || !user.Active || user.IsLocked(now)) return null;
        if (verified == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin(now);
            db.AuditLogs.Add(new AuditLog("Staff", user.Id, user.DisplayName, "staff.login_failed", "StaffUser", user.Id.ToString(), null));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return null;
        }
        if (verified == PasswordVerificationResult.SuccessRehashNeeded) user.SetPasswordHash(Hasher.HashPassword(user, request.Password));
        user.RecordLogin(now);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new StaffSession(user.Id, Hash(token), now, SessionLifetime);
        db.StaffSessions.Add(session);
        db.AuditLogs.Add(new AuditLog("Staff", user.Id, user.DisplayName, "staff.login", "StaffUser", user.Id.ToString(), null));
        await db.SaveChangesAsync(ct);
        await db.StaffSessions.Where(x => x.ExpiresAt < now.AddDays(-7)).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
        await db.Entry(user).Collection(x => x.Roles).LoadAsync(ct);
        return new LoginResult(token, session.ExpiresAt, ToDto(user));
    }

    public async Task<SessionIdentity?> Validate(string token, CancellationToken ct)
    {
        if (token.Length != 64) return null;
        var hash = Hash(token);
        var now = DateTimeOffset.UtcNow;
        var found = await (from session in db.StaffSessions.AsNoTracking()
                           join user in db.StaffUsers.AsNoTracking() on session.StaffUserId equals user.Id
                           where session.TokenHash == hash && session.RevokedAt == null && session.ExpiresAt > now && user.Active
                           select new { session.Id, StaffId = user.Id, user.DisplayName, Roles = user.Roles.Select(r => r.Name).ToList() })
            .SingleOrDefaultAsync(ct);
        return found is null ? null : new SessionIdentity(found.Id, found.StaffId, found.DisplayName, found.Roles);
    }

    public Task Logout(Guid sessionId, CancellationToken ct) => db.StaffSessions
        .Where(x => x.Id == sessionId && x.RevokedAt == null)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), ct);

    public async Task<StaffDto?> GetById(Guid id, CancellationToken ct) =>
        await db.StaffUsers.AsNoTracking().Include(x => x.Roles).SingleOrDefaultAsync(x => x.Id == id, ct) is { } user ? ToDto(user) : null;

    public async Task<IReadOnlyList<StaffDto>> List(CancellationToken ct) =>
        (await db.StaffUsers.AsNoTracking().Include(x => x.Roles).OrderBy(x => x.DisplayName).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<StaffDto> Create(CreateStaffRequest request, CancellationToken ct)
    {
        RequireStrongPassword(request.Password);
        var user = new StaffUser(request.Email, request.DisplayName);
        if (await db.StaffUsers.AnyAsync(x => x.Email == user.Email, ct))
            throw new ConflictException("A staff account already uses that email.");
        user.SetRoles(await FindRoles(request.Roles, ct));
        user.SetPasswordHash(Hasher.HashPassword(user, request.Password));
        db.StaffUsers.Add(user);
        db.Audit(current.Actor, "staff.created", user.Id, "StaffUser", string.Join(",", request.Roles));
        await db.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task<StaffDto> Update(Guid id, UpdateStaffRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serializes owner changes so two requests cannot each remove the other's "last" owner.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(710001)", ct);
        var user = await db.StaffUsers.Include(x => x.Roles).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Staff account not found.");
        var roles = await FindRoles(request.Roles, ct);
        var remainsOwner = request.Active && roles.Any(x => x.Name == StaffRoles.Owner);
        if (!remainsOwner && user.Active && user.Roles.Any(x => x.Name == StaffRoles.Owner) &&
            !await db.StaffUsers.AnyAsync(x => x.Id != id && x.Active && x.Roles.Any(r => r.Name == StaffRoles.Owner), ct))
            throw new BusinessRuleException("At least one active owner is required.");
        user.Rename(request.DisplayName);
        user.SetRoles(roles);
        user.SetActive(request.Active);
        if (!string.IsNullOrEmpty(request.NewPassword))
        {
            RequireStrongPassword(request.NewPassword);
            user.SetPasswordHash(Hasher.HashPassword(user, request.NewPassword));
        }
        db.Audit(current.Actor, "staff.updated", id, "StaffUser", $"active={request.Active}; roles={string.Join(",", request.Roles)}; passwordReset={!string.IsNullOrEmpty(request.NewPassword)}");
        await db.SaveChangesAsync(ct);
        if (!request.Active || !string.IsNullOrEmpty(request.NewPassword)) await RevokeSessions(id, null, ct);
        await tx.CommitAsync(ct);
        return ToDto(user);
    }

    public async Task ChangePassword(Guid id, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await db.StaffUsers.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Staff account not found.");
        if (Hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            throw new BusinessRuleException("The current password is incorrect.");
        RequireStrongPassword(request.NewPassword);
        user.SetPasswordHash(Hasher.HashPassword(user, request.NewPassword));
        db.Audit(current.Actor, "staff.password_changed", id, "StaffUser");
        await db.SaveChangesAsync(ct);
        await RevokeSessions(id, null, ct);
    }

    public async Task ResetOwnerPassword(string email, string newPassword, CancellationToken ct)
    {
        RequireStrongPassword(newPassword);
        var normalized = StaffUser.NormalizeEmail(email);
        var user = await db.StaffUsers.Include(x => x.Roles).SingleOrDefaultAsync(x => x.Email == normalized, ct);
        if (user is null || !user.Active || user.Roles.All(x => x.Name != StaffRoles.Owner))
            throw new NotFoundException("No active owner account uses that email.");
        user.SetPasswordHash(Hasher.HashPassword(user, newPassword));
        db.Audit(current.Actor, "staff.owner_password_reset", user.Id, "StaffUser", "command line");
        await db.SaveChangesAsync(ct);
        await RevokeSessions(user.Id, null, ct);
    }

    public async Task<Page<AuditLogDto>> Audit(int page, int pageSize, string? resourceId, CancellationToken ct)
    {
        var query = db.AuditLogs.AsNoTracking().Where(x => resourceId == null || x.ResourceId == resourceId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AuditLogDto(x.Id, x.OccurredAt, x.ActorType, x.ActorName, x.Action, x.ResourceType, x.ResourceId, x.Detail)).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    private Task<int> RevokeSessions(Guid staffId, Guid? except, CancellationToken ct) => db.StaffSessions
        .Where(x => x.StaffUserId == staffId && x.RevokedAt == null && x.Id != except)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), ct);

    private async Task<List<Role>> FindRoles(string[] names, CancellationToken ct)
    {
        var distinct = names.Distinct().ToArray();
        var roles = await db.Roles.Where(x => distinct.Contains(x.Name)).ToListAsync(ct);
        if (roles.Count != distinct.Length || roles.Count == 0)
            throw new BusinessRuleException($"Roles must be chosen from: {string.Join(", ", StaffRoles.All)}.");
        return roles;
    }

    private static void RequireStrongPassword(string password)
    {
        if (password.Length < MinimumPasswordLength || password.Distinct().Count() < 6)
            throw new BusinessRuleException($"Password must contain at least {MinimumPasswordLength} characters and not be repetitive.");
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static StaffDto ToDto(StaffUser x) => new(x.Id, x.Email, x.DisplayName, x.Roles.Select(r => r.Name).Order().ToList(), x.Active, x.LastLoginAt);
}

public static class AuditExtensions
{
    /// <summary>Adds an audit row to the current unit of work, so it commits or rolls back with the change it describes.</summary>
    public static void Audit(this BusinessDbContext db, Actor actor, string action, object resourceId, string resourceType, string? detail = null) =>
        db.AuditLogs.Add(new AuditLog(actor.Type, actor.Id, actor.Name, action, resourceType, resourceId.ToString()!, detail));
}
