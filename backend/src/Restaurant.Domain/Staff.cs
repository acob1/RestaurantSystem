namespace Restaurant.Domain;

public static class StaffRoles
{
    public const string Owner = "Owner";
    public const string Manager = "Manager";
    public const string Finance = "Finance";
    public const string Kitchen = "Kitchen";
    public const string Support = "Support";
    public static readonly IReadOnlyList<string> All = [Owner, Manager, Finance, Kitchen, Support];
}

public sealed class Role
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    private Role() { }
    public Role(Guid id, string name) { Id = id; Name = name; }
}

public sealed class StaffUser
{
    private const int MaxFailedLogins = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
    private readonly List<Role> _roles = [];

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Email { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public bool Active { get; private set; } = true;
    public int FailedLogins { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; private set; }
    public IReadOnlyList<Role> Roles => _roles;

    private StaffUser() { }
    public StaffUser(string email, string displayName)
    {
        Email = NormalizeEmail(email);
        if (Email.Length is < 3 or > 254 || Email.IndexOf('@') < 1 || Email.EndsWith('@') || Email.Any(char.IsWhiteSpace))
            throw new ArgumentException("A valid email is required.");
        Rename(displayName);
    }

    public static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    public void Rename(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 100)
            throw new ArgumentException("Display name must contain 1–100 characters.");
        DisplayName = displayName.Trim();
    }

    public void SetPasswordHash(string hash) { PasswordHash = hash; FailedLogins = 0; LockedUntil = null; }
    public void SetActive(bool active) => Active = active;

    public void SetRoles(IEnumerable<Role> roles)
    {
        var selected = roles.ToList();
        if (selected.Count == 0) throw new BusinessRuleException("At least one role is required.");
        _roles.RemoveAll(x => selected.All(r => r.Id != x.Id));
        _roles.AddRange(selected.Where(r => _roles.All(x => x.Id != r.Id)));
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil > now;

    public void RecordFailedLogin(DateTimeOffset now)
    {
        if (++FailedLogins < MaxFailedLogins) return;
        LockedUntil = now.Add(LockDuration);
        FailedLogins = 0;
    }

    public void RecordLogin(DateTimeOffset now) { FailedLogins = 0; LockedUntil = null; LastLoginAt = now; }
}

public sealed class StaffSession
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid StaffUserId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    private StaffSession() { }
    public StaffSession(Guid staffUserId, string tokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        StaffUserId = staffUserId; TokenHash = tokenHash; CreatedAt = now; ExpiresAt = now.Add(lifetime);
    }
}

/// <summary>Append-only record. Detail must never contain message text, secrets or receipt links.</summary>
public sealed class AuditLog
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public DateTimeOffset OccurredAt { get; private set; } = DateTimeOffset.UtcNow;
    public string ActorType { get; private set; } = "";
    public Guid? ActorId { get; private set; }
    public string ActorName { get; private set; } = "";
    public string Action { get; private set; } = "";
    public string ResourceType { get; private set; } = "";
    public string ResourceId { get; private set; } = "";
    public string? Detail { get; private set; }
    private AuditLog() { }
    public AuditLog(string actorType, Guid? actorId, string actorName, string action, string resourceType, string resourceId, string? detail)
    {
        ActorType = actorType; ActorId = actorId; ActorName = actorName; Action = action;
        ResourceType = resourceType; ResourceId = resourceId; Detail = detail?.Length > 500 ? detail[..500] : detail;
    }
}
