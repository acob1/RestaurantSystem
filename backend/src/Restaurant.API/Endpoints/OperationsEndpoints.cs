using System.Security.Claims;
using Restaurant.API.Security;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.API.Endpoints;

/// <summary>The assistant, background work, failed events, overview and reports.</summary>
public static class OperationsEndpoints
{
    public static void MapOperations(this RouteGroupBuilder api)
    {
        var assistant = api.MapGroup("/assistant").WithTags("Assistant").RequireAuthorization(Policies.Assistant);
        assistant.MapPost("/context", (AssistantContextRequest request, IAssistantService service, CancellationToken ct) => service.Context(request, ct));
        assistant.MapPost("/turn", (AssistantTurnRequest request, IAssistantService service, CancellationToken ct) => service.Turn(request, ct));

        api.MapPost("/internal/maintenance", (IMaintenanceService service, CancellationToken ct) => service.Run(ct)).WithTags("Events").RequireAuthorization(Policies.Events);
        api.MapGet("/internal/events", (IEventService service, CancellationToken ct) => service.NeedingAttention(ct)).WithTags("Events").RequireAuthorization(Policies.Events);
        api.MapPost("/internal/events/{id:guid}/retry", async (Guid id, IEventService service, CancellationToken ct) =>
        {
            await service.Retry(id, ct);
            return Results.NoContent();
        }).WithTags("Events").RequireAuthorization(Policies.EventsRetry);

        api.MapGet("/reports", (DateOnly? from, DateOnly? to, IReportService service, CancellationToken ct) => service.Report(from, to, ct))
            .WithTags("Reports").RequireAuthorization(Policies.Reports);
        api.MapGet("/overview", (ClaimsPrincipal user, IReportService service, CancellationToken ct) =>
            service.Overview(user.IsInRole(StaffRoles.Owner) || user.IsInRole(StaffRoles.Manager) || user.IsInRole(StaffRoles.Finance), ct))
            .WithTags("Reports").RequireAuthorization(Policies.Staff);
    }
}
