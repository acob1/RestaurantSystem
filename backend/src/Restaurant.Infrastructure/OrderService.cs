using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class OrderService(BusinessDbContext db, ICurrentActor current) : IOrderService
{
    private static readonly long DeliveryFeeMinor = 1500; // 15 GHS flat delivery fee

    public async Task<OrderDto> Checkout(Guid customerId, CheckoutRequest request, CancellationToken ct)
    {
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct)
            ?? throw new NotFoundException("Cart not found.");
        if (cart.Items.Count == 0)
            throw new BusinessRuleException("Cart is empty.");

        var fulfillment = Parse.Name<FulfillmentType>(request.Fulfillment, "fulfillment");
        var orderNumber = GenerateOrderNumber();

        var order = new Order(customerId, orderNumber, fulfillment);
        foreach (var item in cart.Items)
        {
            order.AddItem(item.MenuItemId, item.Name, item.UnitPriceMinor, item.Quantity, item.Instructions);
        }

        if (fulfillment == FulfillmentType.Delivery)
        {
            if (string.IsNullOrWhiteSpace(request.DeliveryAddress))
                throw new BusinessRuleException("Delivery address is required.");
            order.SetDeliveryDetails(request.DeliveryAddress!, request.DeliveryLandmark, DeliveryFeeMinor);
        }

        if (request.Notes is not null)
            order.SetNotes(request.Notes);

        order.TransitionTo(OrderStatus.AwaitingConfirmation);

        db.Orders.Add(order);

        // Record status history
        var history = new OrderStatusHistory(order.Id, OrderStatus.Draft, OrderStatus.AwaitingConfirmation, null, current.Actor.Name);
        db.OrderStatusHistories.Add(history);

        // Clear the cart
        cart.Clear();

        await db.SaveChangesAsync(ct);

        return ToDto(order);
    }

    public async Task<OrderDto?> GetById(Guid id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        return order is null ? null : ToDto(order);
    }

    public async Task<OrderDto?> GetByOrderNumber(string orderNumber, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.OrderNumber == orderNumber, ct);
        return order is null ? null : ToDto(order);
    }

    public async Task<IReadOnlyList<OrderSummaryDto>> GetByCustomer(Guid customerId, CancellationToken ct) =>
        await Summaries(db.Orders.AsNoTracking().Where(x => x.CustomerId == customerId).OrderByDescending(x => x.CreatedAt).Take(100)).ToListAsync(ct);

    public async Task<Page<OrderSummaryDto>> List(int page, int pageSize, string? status, string? search, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            var wanted = status.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Parse.Name<OrderStatus>(x, "status")).ToList();
            query = query.Where(x => wanted.Contains(x.Status));
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x => x.OrderNumber.ToLower().Contains(term) ||
                db.Customers.Any(c => c.Id == x.CustomerId && (c.WhatsAppId.Contains(term) || (c.Name != null && c.Name.ToLower().Contains(term)))));
        }
        var total = await query.CountAsync(ct);
        var items = await Summaries(query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    private IQueryable<OrderSummaryDto> Summaries(IQueryable<Order> orders) => orders.Select(x => new OrderSummaryDto(
        x.Id, x.OrderNumber, x.Status.ToString(), x.TotalMinor, x.CreatedAt, x.Items.Count, x.Fulfillment.ToString(),
        db.Customers.Where(c => c.Id == x.CustomerId).Select(c => c.Name ?? c.WhatsAppId).First()));

    public async Task<IReadOnlyList<OrderHistoryDto>> History(Guid id, CancellationToken ct) => await db.OrderStatusHistories.AsNoTracking()
        .Where(x => x.OrderId == id).OrderBy(x => x.ChangedAt)
        .Select(x => new OrderHistoryDto(x.FromStatus.ToString(), x.ToStatus.ToString(), x.Reason, x.ChangedBy, x.ChangedAt)).ToListAsync(ct);

    public Task<OrderDto> UpdateStatus(Guid id, UpdateOrderStatusRequest request, CancellationToken ct)
    {
        var status = Parse.Name<OrderStatus>(request.Status, "status");
        if (!Order.StaffProgressStatuses.Contains(status))
            throw new BusinessRuleException($"{status} cannot be set directly. Payment and cancellation have their own operations.");
        return Transition(id, status, request.Reason, ct);
    }

    public Task<OrderDto> Cancel(Guid id, string? reason, CancellationToken ct) => Transition(id, OrderStatus.Cancelled, reason, ct);

    private async Task<OrderDto> Transition(Guid id, OrderStatus status, string? reason, CancellationToken ct)
    {
        var order = await db.Orders.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Order not found.");
        var previous = order.Status;
        order.TransitionTo(status);
        db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, previous, status, reason, current.Actor.Name));
        db.Audit(current.Actor, "order.status", order.Id, "Order", $"{previous} → {status}");
        await db.SaveChangesAsync(ct);
        return ToDto(order);
    }

    public string GenerateOrderNumber()
    {
        var date = DateTime.UtcNow.ToString("yyyyMMdd");
        var random = Random.Shared.Next(1000, 9999);
        return $"RST-{date}-{random}";
    }

    private static OrderDto ToDto(Order order) => new(
        order.Id,
        order.CustomerId,
        order.OrderNumber,
        order.Status.ToString(),
        order.Fulfillment.ToString(),
        order.DeliveryAddress,
        order.DeliveryLandmark,
        order.SubtotalMinor,
        order.DeliveryFeeMinor,
        order.DiscountMinor,
        order.TotalMinor,
        order.Items.Select(i => new Application.OrderItemDto(i.Id, i.MenuItemId, i.Name, i.UnitPriceMinor, i.Quantity, i.Instructions, i.LineTotalMinor)).ToList(),
        order.CreatedAt,
        order.PaidAt,
        order.CompletedAt,
        order.Notes
    );
}
