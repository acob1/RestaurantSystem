using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public static class OrderTransitions
{
    /// <summary>Every change to an order or its payments takes this lock first, so staff, webhooks and expiry never race.</summary>
    public static async Task LockOrder(this BusinessDbContext db, Guid orderId, CancellationToken ct)
    {
        var found = await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM "Orders" WHERE "Id" = {orderId} FOR UPDATE""").ToListAsync(ct);
        if (found.Count != 1) throw new NotFoundException("Order not found.");
    }

    /// <summary>
    /// The only way an existing order changes status: validates the move, records history and audit, and settles reserved stock.
    /// Must run inside a transaction; the caller saves.
    /// </summary>
    public static async Task Move(this BusinessDbContext db, Order order, OrderStatus status, string? reason, Actor actor, CancellationToken ct)
    {
        if (reason?.Length > 500) throw new BusinessRuleException("Reason must be at most 500 characters.");
        var previous = order.Status;
        order.TransitionTo(status);
        db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, previous, status, reason, actor.Name));
        db.Audit(actor, "order.status", order.Id, "Order", $"{previous} → {status}");

        // A customer who cancels or starts paying in chat already gets a reply there.
        if (status is not (OrderStatus.AwaitingConfirmation or OrderStatus.Accepted) &&
            !(actor.Type == "Automation" && status is OrderStatus.Cancelled or OrderStatus.AwaitingPayment) && (previous != OrderStatus.AwaitingConfirmation || status == OrderStatus.Cancelled))
            db.OutboxEvents.Add(new OutboxEvent(status == OrderStatus.AwaitingPayment ? "payment.rejected" : "order." + status, order.Id, order.CustomerId, reason));

        if (status == OrderStatus.Paid)
            await db.InventoryReservations.Where(x => x.OrderId == order.Id && x.State == ReservationState.Reserved)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, ReservationState.Committed), ct);
        // Food that has not been started goes back on sale.
        else if (status is OrderStatus.Cancelled or OrderStatus.Expired or OrderStatus.Refunded &&
                 previous is not (OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.OutForDelivery or OrderStatus.Completed))
            foreach (var held in await db.InventoryReservations.AsNoTracking().Where(x => x.OrderId == order.Id && x.State != ReservationState.Released).OrderBy(x => x.MenuItemId).ToListAsync(ct))
            {
                var released = await db.InventoryReservations.Where(x => x.Id == held.Id && x.State != ReservationState.Released)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, ReservationState.Released), ct);
                if (released == 1)
                    await db.MenuItems.Where(x => x.Id == held.MenuItemId && x.StockQuantity != null)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity + held.Quantity), ct);
            }
    }
}
