using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.API.Security;

public static class Policies
{
    public const string Staff = "staff";
    /// <summary>Acting for a customer: conversation, cart, checkout, starting a payment, submitting evidence.</summary>
    public const string Ordering = "ordering";
    public const string OrdersRead = "orders.read";
    public const string OrdersProgress = "orders.progress";
    public const string OrdersCancel = "orders.cancel";
    public const string PaymentsReview = "payments.review";
    public const string Customers = "customers";
    public const string MenuWrite = "menu.write";
    public const string MenuAvailability = "menu.availability";
    public const string Settings = "settings";
    public const string StaffAdmin = "staff.admin";
    public const string Reports = "reports";
    public const string Events = "events";
    /// <summary>Turning a customer's message into an action. Only the automation service speaks for customers.</summary>
    public const string Assistant = "assistant";
    /// <summary>Sending an uncertain message again is a human judgement.</summary>
    public const string EventsRetry = "events.retry";

    /// <summary>Claimed only by the n8n service token. It is deliberately absent from every financial and status policy.</summary>
    public const string AutomationRole = "Automation";

    public static void Configure(AuthorizationOptions options)
    {
        void Add(string name, params string[] roles) => options.AddPolicy(name, p => p.RequireRole(roles));
        Add(Staff, [.. StaffRoles.All]);
        Add(Ordering, AutomationRole, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Support);
        Add(OrdersRead, [AutomationRole, .. StaffRoles.All]);
        Add(OrdersProgress, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Kitchen);
        Add(OrdersCancel, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Support);
        Add(PaymentsReview, StaffRoles.Owner, StaffRoles.Finance);
        Add(Customers, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Support);
        Add(MenuWrite, StaffRoles.Owner, StaffRoles.Manager);
        Add(MenuAvailability, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Kitchen);
        Add(Settings, StaffRoles.Owner, StaffRoles.Manager);
        Add(StaffAdmin, StaffRoles.Owner);
        Add(Reports, AutomationRole, StaffRoles.Owner, StaffRoles.Manager, StaffRoles.Finance);
        Add(Events, AutomationRole, StaffRoles.Owner, StaffRoles.Manager);
        Add(Assistant, AutomationRole);
        Add(EventsRetry, StaffRoles.Owner, StaffRoles.Manager);
        // Any endpoint that forgets to declare a policy is owner-only rather than public.
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireRole(StaffRoles.Owner).Build();
        options.DefaultPolicy = options.GetPolicy(Staff)!;
    }
}

/// <summary>
/// Authenticates either a staff session (Authorization: Bearer) or the automation service (X-Restaurant-Service-Token).
/// Tokens travel in explicit headers, never cookies, so browsers cannot attach them to forged cross-site requests.
/// </summary>
public sealed class RestaurantAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, IStaffService staff, IConfiguration config) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Restaurant";
    public const string ServiceHeader = "X-Restaurant-Service-Token";
    public const string SessionClaim = "session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers.TryGetValue(ServiceHeader, out var service))
        {
            if (!SecretComparer.Matches(config["Automation:SharedSecret"], service.ToString()))
                return AuthenticateResult.Fail("Invalid service token.");
            return Success([new Claim(ClaimTypes.Name, "Automation"), new Claim(ClaimTypes.Role, Policies.AutomationRole)]);
        }

        var authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var session = await staff.Validate(authorization[7..].Trim(), Context.RequestAborted);
        if (session is null) return AuthenticateResult.Fail("Session is invalid or expired.");
        return Success([
            new Claim(ClaimTypes.NameIdentifier, session.StaffId.ToString()), new Claim(ClaimTypes.Name, session.DisplayName),
            new Claim(SessionClaim, session.SessionId.ToString()), .. session.Roles.Select(x => new Claim(ClaimTypes.Role, x))]);
    }

    private static AuthenticateResult Success(IEnumerable<Claim> claims) => AuthenticateResult.Success(
        new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
}

public static class SecretComparer
{
    public const int MinimumSecretLength = 24;

    /// <summary>Constant-time comparison. An unset or short configured secret never matches anything.</summary>
    public static bool Matches(string? expected, string supplied) =>
        expected is { Length: >= MinimumSecretLength } && supplied.Length > 0 && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(supplied)));
}

public sealed class HttpActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public Actor Actor
    {
        get
        {
            var user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true) return Actor.System;
            var name = user.Identity.Name ?? "Unknown";
            return Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                ? new Actor("Staff", id, name) : new Actor("Automation", null, name);
        }
    }
}
