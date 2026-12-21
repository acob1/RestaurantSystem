using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Restaurant.API.Security;

public static class RateLimits
{
    public const string Login = "login";
    public const string Webhook = "webhook";

    public static void Configure(RateLimiterOptions options, IConfiguration config)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        FixedWindowRateLimiterOptions Minute(string key, int fallback) =>
            new() { PermitLimit = config.GetValue($"RateLimits:{key}PerMinute", fallback), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 };
        // One budget per signed-in staff member, one for the automation service, one per anonymous address.
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            http.Request.Path.StartsWithSegments("/health") ? RateLimitPartition.GetNoLimiter("health")
            : http.User.Identity?.IsAuthenticated == true
                ? RateLimitPartition.GetFixedWindowLimiter("user:" + (http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "automation"), _ => Minute("User", 600))
                : RateLimitPartition.GetFixedWindowLimiter("ip:" + Address(http), _ => Minute("Anonymous", 300)));
        options.AddPolicy(Login, http => RateLimitPartition.GetFixedWindowLimiter("login:" + Address(http), _ => Minute("Login", 10)));
        options.AddPolicy(Webhook, _ => RateLimitPartition.GetFixedWindowLimiter("webhook", _ => Minute("Webhook", 300)));
    }

    private static string Address(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
