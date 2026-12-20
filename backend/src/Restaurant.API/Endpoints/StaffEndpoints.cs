using System.Security.Claims;
using Restaurant.API.Security;
using Restaurant.Application;

namespace Restaurant.API.Endpoints;

public static class StaffEndpoints
{
    public static void MapStaff(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Authentication");
        auth.MapPost("/login", async (LoginRequest request, IStaffService staff, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return await staff.Login(request, ct) is { } result ? Results.Ok(result)
                : Results.Problem("Email or password is incorrect, or the account is temporarily locked.", statusCode: 401);
        }).AllowAnonymous().RequireRateLimiting(RateLimits.Login);
        auth.MapPost("/logout", async (ClaimsPrincipal user, IStaffService staff, CancellationToken ct) =>
        {
            await staff.Logout(Guid.Parse(user.FindFirstValue(RestaurantAuthenticationHandler.SessionClaim)!), ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Staff);
        auth.MapGet("/me", async (ClaimsPrincipal user, IStaffService staff, CancellationToken ct) =>
            await staff.GetById(StaffId(user), ct) is { } me ? Results.Ok(me) : Results.NotFound()).RequireAuthorization(Policies.Staff);
        auth.MapPost("/password", async (ClaimsPrincipal user, ChangePasswordRequest request, IStaffService staff, CancellationToken ct) =>
        {
            await staff.ChangePassword(StaffId(user), request, ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Staff).RequireRateLimiting(RateLimits.Login);

        var admin = api.MapGroup("/staff").WithTags("Staff").RequireAuthorization(Policies.StaffAdmin);
        admin.MapGet("/", (IStaffService staff, CancellationToken ct) => staff.List(ct));
        admin.MapPost("/", async (CreateStaffRequest request, IStaffService staff, CancellationToken ct) =>
        {
            var created = await staff.Create(request, ct);
            return Results.Created($"/api/v1/staff/{created.Id}", created);
        });
        admin.MapPut("/{id:guid}", (Guid id, UpdateStaffRequest request, IStaffService staff, CancellationToken ct) => staff.Update(id, request, ct));
        api.MapGet("/audit", (IStaffService staff, int? page, int? pageSize, string? resourceId, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return staff.Audit(p, size, resourceId, ct);
        }).WithTags("Staff").RequireAuthorization(Policies.StaffAdmin);
    }

    private static Guid StaffId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
