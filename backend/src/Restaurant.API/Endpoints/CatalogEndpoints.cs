using Restaurant.API.Security;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.API.Endpoints;

public static class CatalogEndpoints
{
    public static void MapCatalog(this RouteGroupBuilder api)
    {
        api.MapGet("/system/status", () => new SystemStatusDto("Development", "Test", "GHS",
            ["Staff authentication", "Menu", "Customers", "Carts", "Orders", "Payments", "Conversations", "WhatsApp webhooks"], []))
            .WithTags("System").AllowAnonymous();
        api.MapGet("/restaurant", async Task<IResult> (ICatalogQueries queries, CancellationToken ct) =>
            await queries.Restaurant(ct) is { } restaurant ? Results.Ok(restaurant) : Results.NotFound()).WithTags("Restaurant").AllowAnonymous();
        api.MapGet("/menu/categories", (ICatalogQueries queries, CancellationToken ct) => queries.Categories(ct)).WithTags("Menu").AllowAnonymous();
        api.MapGet("/menu/items", (ICatalogQueries queries, int? page, int? pageSize, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return queries.Items(p, size, false, ct);
        }).WithTags("Menu").AllowAnonymous();
        api.MapGet("/menu/items/{id:guid}", async (Guid id, ICatalogQueries queries, CancellationToken ct) =>
            await queries.ItemById(id, false, ct) is { } item ? Results.Ok(item) : Results.NotFound()).WithTags("Menu").AllowAnonymous();

        // Policies on a group and its endpoints add up, so the wider permission needs its own group.
        var stock = api.MapGroup("/menu").WithTags("Menu management").RequireAuthorization(Policies.MenuAvailability);
        stock.MapGet("/manage/items", (ICatalogQueries queries, int? page, int? pageSize, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return queries.Items(p, size, true, ct);
        });
        stock.MapPatch("/items/{id:guid}/availability", (Guid id, AvailabilityRequest request, IMenuService service, CancellationToken ct) =>
            service.SetAvailability(id, request.Available, ct));

        var menu = api.MapGroup("/menu").WithTags("Menu management").RequireAuthorization(Policies.MenuWrite);
        menu.MapPost("/categories", async (SaveCategoryRequest request, IMenuService service, CancellationToken ct) =>
            Results.Created((string?)null, await service.CreateCategory(request, ct)));
        menu.MapPut("/categories/{id:guid}", (Guid id, SaveCategoryRequest request, IMenuService service, CancellationToken ct) => service.UpdateCategory(id, request, ct));
        menu.MapDelete("/categories/{id:guid}", async (Guid id, IMenuService service, CancellationToken ct) => { await service.DeleteCategory(id, ct); return Results.NoContent(); });
        menu.MapPost("/items", async (SaveMenuItemRequest request, IMenuService service, CancellationToken ct) =>
        {
            var item = await service.CreateItem(request, ct);
            return Results.Created($"/api/v1/menu/items/{item.Id}", item);
        });
        menu.MapPut("/items/{id:guid}", (Guid id, SaveMenuItemRequest request, IMenuService service, CancellationToken ct) => service.UpdateItem(id, request, ct));
        menu.MapDelete("/items/{id:guid}", async (Guid id, IMenuService service, CancellationToken ct) => { await service.ArchiveItem(id, ct); return Results.NoContent(); });
        // Antiforgery protects cookie sessions; this API authenticates with explicit headers only.
        menu.MapPut("/items/{id:guid}/image", async (Guid id, IFormFile file, IMenuService service, CancellationToken ct) =>
        {
            if (file.Length > Infrastructure.ImageFile.MaxBytes) throw new BusinessRuleException("Images must be 5 MB or smaller.");
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            return await service.SetImage(id, buffer.ToArray(), ct);
        }).DisableAntiforgery().WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6 * 1024 * 1024));
        menu.MapDelete("/items/{id:guid}/image", (Guid id, IMenuService service, CancellationToken ct) => service.RemoveImage(id, ct));
        menu.MapGet("/promotions", (IMenuService service, CancellationToken ct) => service.Promotions(ct));
        menu.MapPost("/promotions", async (SavePromotionRequest request, IMenuService service, CancellationToken ct) =>
            Results.Created((string?)null, await service.SavePromotion(null, request, ct)));
        menu.MapPut("/promotions/{id:guid}", (Guid id, SavePromotionRequest request, IMenuService service, CancellationToken ct) => service.SavePromotion(id, request, ct));
        menu.MapDelete("/promotions/{id:guid}", async (Guid id, IMenuService service, CancellationToken ct) => { await service.DeletePromotion(id, ct); return Results.NoContent(); });

        var settings = api.MapGroup("/settings").WithTags("Settings").RequireAuthorization(Policies.Settings);
        settings.MapGet("/", (ISettingsService service, CancellationToken ct) => service.Get(ct));
        settings.MapPut("/", (SaveSettingsRequest request, ISettingsService service, CancellationToken ct) => service.Save(request, ct));
        // Where customers send money is an owner decision.
        settings.MapPut("/payment-details", (PaymentDetailsDto request, ISettingsService service, CancellationToken ct) => service.SavePaymentDetails(request, ct))
            .RequireAuthorization(Policies.StaffAdmin);
    }
}
