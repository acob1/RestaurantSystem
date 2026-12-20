using Restaurant.API.Security;
using Restaurant.Application;

namespace Restaurant.API.Endpoints;

public sealed record GetOrCreateSessionRequest(string WhatsAppId);

public static class CustomerEndpoints
{
    public static void MapCustomers(this RouteGroupBuilder api)
    {
        var customers = api.MapGroup("/customers").WithTags("Customers").RequireAuthorization(Policies.Customers);
        customers.MapGet("/", (ICustomerService service, int? page, int? pageSize, string? search, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return service.List(p, size, search, ct);
        });
        customers.MapGet("/{id:guid}", async (Guid id, ICustomerService service, CancellationToken ct) =>
            await service.GetById(id, ct) is { } customer ? Results.Ok(customer) : Results.NotFound());
        customers.MapPatch("/{id:guid}", (Guid id, UpdateCustomerRequest request, ICustomerService service, CancellationToken ct) =>
            service.Update(id, request, ct));

        var carts = api.MapGroup("/customers/{customerId:guid}/cart").WithTags("Cart").RequireAuthorization(Policies.Ordering);
        carts.MapGet("/", async (Guid customerId, ICartService service, CancellationToken ct) =>
            await service.GetCartByCustomerId(customerId, ct) is { } cart ? Results.Ok(cart) : Results.NotFound());
        carts.MapPost("/items", async (Guid customerId, AddToCartRequest request, ICartService service, CancellationToken ct) =>
            Results.Created($"/api/v1/customers/{customerId}/cart", await service.AddItem(customerId, request, ct)));
        carts.MapPatch("/items/{itemId:guid}", (Guid customerId, Guid itemId, UpdateCartItemRequest request, ICartService service, CancellationToken ct) =>
            service.UpdateItemQuantity(customerId, itemId, request.Quantity, ct));
        carts.MapDelete("/items/{itemId:guid}", (Guid customerId, Guid itemId, ICartService service, CancellationToken ct) =>
            service.RemoveItem(customerId, itemId, ct));
        carts.MapDelete("/", async (Guid customerId, ICartService service, CancellationToken ct) =>
        {
            await service.ClearCart(customerId, ct);
            return Results.NoContent();
        });

        customers.MapGet("/{id:guid}/conversation", async (Guid id, IConversationService service, CancellationToken ct) =>
            await service.Latest(id, ct) is { } session ? Results.Ok(session) : Results.NotFound());

        api.MapPost("/conversations/session", async (GetOrCreateSessionRequest request, IConversationService service, ICustomerService customerService, CancellationToken ct) =>
        {
            var customer = await customerService.GetOrCreate(request.WhatsAppId, ct);
            return Results.Ok(new { session = await service.GetOrCreateSession(customer.Id, ct), customer });
        }).WithTags("Conversations").RequireAuthorization(Policies.Ordering);

        // Reading and answering chats is a staff permission. The automation service has no access to stored conversations.
        var chats = api.MapGroup("/conversations").WithTags("Conversations").RequireAuthorization(Policies.Customers);
        chats.MapGet("/handoffs", (IConversationService service, CancellationToken ct) => service.Handoffs(ct));
        chats.MapGet("/session/{sessionId:guid}/messages", (Guid sessionId, int? limit, IConversationService service, CancellationToken ct) =>
            service.GetMessages(sessionId, Math.Clamp(limit ?? 50, 1, 200), ct));
        chats.MapPost("/session/{sessionId:guid}/handoff", (Guid sessionId, HandoffRequest request, IConversationService service, CancellationToken ct) =>
            service.HandOff(sessionId, request.Reason, ct));
        chats.MapPost("/session/{sessionId:guid}/reply", async (Guid sessionId, StaffReplyRequest request, IConversationService service, CancellationToken ct) =>
            Results.Created((string?)null, await service.Reply(sessionId, request.Text, ct)));
        chats.MapPost("/session/{sessionId:guid}/resolve", (Guid sessionId, IConversationService service, CancellationToken ct) => service.Resolve(sessionId, ct));
    }
}
