using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class OrderService(BusinessDbContext db, ICurrentActor current, TimeProvider time) : IOrderService
{
    public async Task<OrderDto> Checkout(Guid customerId, CheckoutRequest request, CancellationToken ct)
    {
        var fulfillment = Parse.Name<FulfillmentType>(request.Fulfillment, "fulfillment");
        var settings = await db.CurrentSettings(ct);
        var zone = await db.Restaurants.AsNoTracking().Select(x => x.TimeZone).FirstOrDefaultAsync(ct) ?? "Africa/Accra";
        var localNow = LocalTime.Now(time, zone);
        if (settings.OrderingPaused) throw new BusinessRuleException("Ordering is paused at the moment. Please try again later.");
        if (!settings.IsOpen(localNow)) throw new BusinessRuleException("The restaurant is closed right now.");
        if (fulfillment == FulfillmentType.Delivery)
        {
            if (!settings.DeliveryEnabled) throw new BusinessRuleException("Delivery is not available right now. Please choose pickup.");
            if (string.IsNullOrWhiteSpace(request.DeliveryAddress)) throw new BusinessRuleException("Delivery address is required.");
        }

        await using var tx = await db.LockCustomer(customerId, ct);
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct) ?? throw new NotFoundException("Cart not found.");
        if (cart.Items.Count == 0) throw new BusinessRuleException("Cart is empty.");

        var ids = cart.Items.Select(x => x.MenuItemId).Distinct().ToList();
        var menu = await db.MenuItems.AsNoTracking().Include(x => x.Variants).Include(x => x.Addons).Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var oldSubtotal = cart.SubtotalMinor;
        foreach (var item in cart.Items)
        {
            var price = menu[item.MenuItemId].Price(item.VariantId, item.AddonIds);
            item.Reprice(price.UnitPriceMinor, price.Label);
        }
        if (cart.SubtotalMinor != oldSubtotal)
        {
            // Never charge an amount the customer has not seen: save the new prices and ask them to confirm.
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            throw new ConflictException($"Menu prices changed. Your new subtotal is GHS {cart.SubtotalMinor / 100m:0.00}. Please check your cart and confirm again.");
        }

        var order = new Order(customerId, await NextOrderNumber(DateOnly.FromDateTime(localNow), ct), fulfillment);
        foreach (var item in cart.Items) order.AddItem(item.MenuItemId, item.Name, item.UnitPriceMinor, item.Quantity, item.Instructions, item.Options);
        if (fulfillment == FulfillmentType.Delivery) order.SetDeliveryDetails(request.DeliveryAddress!, request.DeliveryLandmark, settings.DeliveryFeeMinor);
        var now = time.GetUtcNow();
        var best = (await db.Promotions.AsNoTracking().Where(x => x.Active && x.StartsAt <= now && x.EndsAt > now).ToListAsync(ct))
            .Select(x => (x.Name, Discount: x.DiscountFor(order.SubtotalMinor, now))).OrderByDescending(x => x.Discount).FirstOrDefault();
        if (best.Discount > 0) order.ApplyDiscount(best.Discount, best.Name);
        order.SetNotes(request.Notes);
        order.SetPaymentDue(now.AddMinutes(settings.PaymentWindowMinutes));
        order.TransitionTo(OrderStatus.AwaitingConfirmation);
        db.Orders.Add(order);
        db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, OrderStatus.Draft, OrderStatus.AwaitingConfirmation, null, current.Actor.Name));

        // Ordered by id so two checkouts sharing dishes always lock stock rows in the same sequence.
        foreach (var line in cart.Items.GroupBy(x => x.MenuItemId).Select(g => (Id: g.Key, Quantity: g.Sum(x => x.Quantity))).OrderBy(x => x.Id))
        {
            if (menu[line.Id].StockQuantity is null) continue;
            var reserved = await db.MenuItems.Where(x => x.Id == line.Id && x.StockQuantity >= line.Quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity - line.Quantity), ct);
            if (reserved != 1) throw new BusinessRuleException($"There is not enough {menu[line.Id].Name} left for that quantity.");
            db.InventoryReservations.Add(new InventoryReservation(order.Id, line.Id, line.Quantity));
        }
        cart.Clear();
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return ToDto(order);
    }

    private async Task<string> NextOrderNumber(DateOnly day, CancellationToken ct)
    {
        var next = (await db.Database.SqlQuery<int>($"""
            INSERT INTO "OrderNumberCounters" ("Day", "Last") VALUES ({day}, 1)
            ON CONFLICT ("Day") DO UPDATE SET "Last" = "OrderNumberCounters"."Last" + 1 RETURNING "Last" AS "Value"
            """).ToListAsync(ct)).Single();
        return $"RST-{day:yyyyMMdd}-{next:0000}";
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
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockOrder(id, ct);
        var order = await db.Orders.Include(x => x.Items).SingleAsync(x => x.Id == id, ct);
        await db.Move(order, status, reason, current.Actor, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(order);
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
        order.Items.Select(i => new Application.OrderItemDto(i.Id, i.MenuItemId, i.Name, i.UnitPriceMinor, i.Quantity, i.Instructions, i.LineTotalMinor, i.Options)).ToList(),
        order.CreatedAt,
        order.PaymentDueAt,
        order.PaidAt,
        order.CompletedAt,
        order.Notes,
        order.PromotionName
    );
}
