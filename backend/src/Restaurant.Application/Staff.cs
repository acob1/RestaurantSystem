using System.ComponentModel.DataAnnotations;

namespace Restaurant.Application;

public sealed record LoginRequest([Required, StringLength(254)] string Email, [Required, StringLength(200)] string Password);
public sealed record StaffDto(Guid Id, string Email, string DisplayName, IReadOnlyList<string> Roles, bool Active, DateTimeOffset? LastLoginAt);
public sealed record LoginResult(string Token, DateTimeOffset ExpiresAt, StaffDto Staff);
public sealed record CreateStaffRequest([Required, StringLength(254)] string Email, [Required, StringLength(100)] string DisplayName,
    [Required, StringLength(200)] string Password, [Required] string[] Roles);
public sealed record UpdateStaffRequest([Required, StringLength(100)] string DisplayName, [Required] string[] Roles, bool Active, string? NewPassword);
public sealed record ChangePasswordRequest([Required] string CurrentPassword, [Required, StringLength(200)] string NewPassword);
public sealed record AuditLogDto(Guid Id, DateTimeOffset OccurredAt, string ActorType, string ActorName, string Action, string ResourceType, string ResourceId, string? Detail);

/// <summary>Who is performing the current operation: a staff member, the automation service, or the system itself.</summary>
public sealed record Actor(string Type, Guid? Id, string Name)
{
    public static readonly Actor System = new("System", null, "System");
}
public interface ICurrentActor { Actor Actor { get; } }

public sealed record SessionIdentity(Guid SessionId, Guid StaffId, string DisplayName, IReadOnlyList<string> Roles);

public interface IStaffService
{
    /// <summary>Returns null for any failure, so callers cannot learn which accounts exist.</summary>
    Task<LoginResult?> Login(LoginRequest request, CancellationToken ct);
    Task<SessionIdentity?> Validate(string token, CancellationToken ct);
    Task Logout(Guid sessionId, CancellationToken ct);
    Task<StaffDto?> GetById(Guid id, CancellationToken ct);
    Task<IReadOnlyList<StaffDto>> List(CancellationToken ct);
    Task<StaffDto> Create(CreateStaffRequest request, CancellationToken ct);
    Task<StaffDto> Update(Guid id, UpdateStaffRequest request, CancellationToken ct);
    Task ChangePassword(Guid id, ChangePasswordRequest request, CancellationToken ct);
    /// <summary>Recovery for a locked-out owner, run only from the server's command line. Clears the lockout and signs out every session.</summary>
    Task ResetOwnerPassword(string email, string newPassword, CancellationToken ct);
    Task<Page<AuditLogDto>> Audit(int page, int pageSize, string? resourceId, CancellationToken ct);
}
