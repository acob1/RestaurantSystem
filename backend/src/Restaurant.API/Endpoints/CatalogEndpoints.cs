using Restaurant.Application;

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
            return queries.Items(p, size, ct);
        }).WithTags("Menu").AllowAnonymous();
    }
}
