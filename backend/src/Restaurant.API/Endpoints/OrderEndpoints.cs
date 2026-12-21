using System.Security.Claims;
using Restaurant.API.Security;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.API.Endpoints;

public sealed record CancelOrderRequest(string? Reason);

public static class OrderEndpoints
{
    public static void MapOrders(this RouteGroupBuilder api)
    {
        api.MapPost("/customers/{customerId:guid}/checkout", async (Guid customerId, CheckoutRequest request, IOrderService service, CancellationToken ct) =>
        {
            var order = await service.Checkout(customerId, request, ct);
            return Results.Created($"/api/v1/orders/{order.Id}", order);
        }).WithTags("Orders").RequireAuthorization(Policies.Ordering);
        api.MapGet("/customers/{customerId:guid}/orders", (Guid customerId, IOrderService service, CancellationToken ct) =>
            service.GetByCustomer(customerId, ct)).WithTags("Orders").RequireAuthorization(Policies.Ordering);

        var orders = api.MapGroup("/orders").WithTags("Orders").RequireAuthorization(Policies.OrdersRead);
        orders.MapGet("/", (IOrderService service, int? page, int? pageSize, string? status, string? search, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return service.List(p, size, status, search, ct);
        });
        orders.MapGet("/{id:guid}", async (Guid id, IOrderService service, CancellationToken ct) =>
            await service.GetById(id, ct) is { } order ? Results.Ok(order) : Results.NotFound());
        orders.MapGet("/number/{orderNumber}", async (string orderNumber, IOrderService service, CancellationToken ct) =>
            await service.GetByOrderNumber(orderNumber, ct) is { } order ? Results.Ok(order) : Results.NotFound());
        orders.MapGet("/{id:guid}/history", (Guid id, IOrderService service, CancellationToken ct) => service.History(id, ct));
        orders.MapPatch("/{id:guid}/status", (Guid id, UpdateOrderStatusRequest request, IOrderService service, CancellationToken ct) =>
            service.UpdateStatus(id, request, ct)).RequireAuthorization(Policies.OrdersProgress);
        orders.MapPost("/{id:guid}/cancel", (Guid id, CancelOrderRequest? request, IOrderService service, CancellationToken ct) =>
            service.Cancel(id, request?.Reason, ct)).RequireAuthorization(Policies.OrdersCancel);
    }
}
