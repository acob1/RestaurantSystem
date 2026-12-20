using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class ReportService(BusinessDbContext db, IPaymentService payments, IEventService events, TimeProvider time) : IReportService
{
    private static readonly OrderStatus[] Kitchen = [OrderStatus.Paid, OrderStatus.Accepted, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery];

    public async Task<OverviewDto> Overview(bool includeRevenue, CancellationToken ct)
    {
        var zone = await Zone(ct);
        var (start, _) = Bounds(Today(zone), zone);
        var orders = db.Orders.AsNoTracking();
        return new(await orders.CountAsync(x => x.CreatedAt >= start, ct),
            await orders.CountAsync(x => x.Status == OrderStatus.AwaitingConfirmation || x.Status == OrderStatus.AwaitingPayment, ct),
            await orders.CountAsync(x => x.Status == OrderStatus.PaymentUnderReview, ct),
            await orders.CountAsync(x => Kitchen.Contains(x.Status), ct),
            await orders.CountAsync(x => x.Status == OrderStatus.Completed && x.CompletedAt >= start, ct),
            await db.ConversationSessions.CountAsync(x => x.State == ConversationState.HandedOff, ct),
            (await events.NeedingAttention(ct)).Count,
            includeRevenue ? await db.PaymentTransactions.Where(x => x.Kind == TransactionKind.Charge && x.State == TransactionState.Applied && x.CreatedAt >= start).SumAsync(x => x.AmountMinor, ct) : null,
            await (from h in db.OrderStatusHistories.AsNoTracking() join o in orders on h.OrderId equals o.Id orderby h.ChangedAt descending
                   select new RecentChangeDto(o.Id, o.OrderNumber, h.FromStatus.ToString(), h.ToStatus.ToString(), h.ChangedBy, h.ChangedAt)).Take(10).ToListAsync(ct));
    }

    public async Task<ReportDto> Report(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var zone = await Zone(ct);
        var last = to ?? from ?? Today(zone);
        var first = from ?? last;
        if (last < first || last.DayNumber - first.DayNumber > 92) throw new BusinessRuleException("Choose a period of 1 to 93 days.");
        var (start, _) = Bounds(first, zone);
        var (_, end) = Bounds(last, zone);
        DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

        var orders = await db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end).Select(x => new { x.CreatedAt, x.Status }).ToListAsync(ct);
        var money = await db.PaymentTransactions.AsNoTracking().Where(x => x.State == TransactionState.Applied && x.UpdatedAt >= start && x.UpdatedAt < end)
            .Select(x => new { x.Kind, x.AmountMinor, x.UpdatedAt }).ToListAsync(ct);
        var failed = await db.PaymentAttempts.AsNoTracking().Where(x => x.Status == PaymentStatus.Failed && x.UpdatedAt >= start && x.UpdatedAt < end).Select(x => x.UpdatedAt).ToListAsync(ct);
        var days = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(first.AddDays).Select(day =>
        {
            var today = orders.Where(x => Day(x.CreatedAt) == day).ToList();
            var moved = money.Where(x => Day(x.UpdatedAt) == day).ToList();
            return new ReportDayDto(day, today.Count, today.Count(x => x.Status == OrderStatus.Completed), today.Count(x => x.Status is OrderStatus.Cancelled or OrderStatus.Expired),
                moved.Count(x => x.Kind == TransactionKind.Charge), failed.Count(x => Day(x) == day),
                moved.Where(x => x.Kind == TransactionKind.Charge).Sum(x => x.AmountMinor), moved.Where(x => x.Kind == TransactionKind.Refund).Sum(x => x.AmountMinor));
        }).ToList();
        var top = await (from i in db.Set<OrderItem>().AsNoTracking() join o in db.Orders.AsNoTracking() on i.OrderId equals o.Id
                         where o.PaidAt >= start && o.PaidAt < end && o.Status != OrderStatus.Refunded
                         group i by i.Name into g orderby g.Sum(x => x.Quantity) descending, g.Key
                         select new TopItemDto(g.Key, g.Sum(x => x.Quantity), g.Sum(x => x.UnitPriceMinor * x.Quantity))).Take(10).ToListAsync(ct);
        var pending = (await payments.Reconciliation(ct)).Count;
        static string Money(long minor) => "GHS " + (minor / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        // Ready-made text for the daily WhatsApp report, so n8n never calculates money.
        var summary = $"Report for {(first == last ? $"{first:yyyy-MM-dd}" : $"{first:yyyy-MM-dd} to {last:yyyy-MM-dd}")} (test payments)\nOrders: {days.Sum(x => x.Orders)}, completed: {days.Sum(x => x.Completed)}, cancelled or expired: {days.Sum(x => x.Cancelled)}\n" +
            $"Verified payments: {days.Sum(x => x.PaymentsVerified)}, {Money(days.Sum(x => x.RevenueMinor))}\nRefunds: {Money(days.Sum(x => x.RefundedMinor))}, failed payments: {days.Sum(x => x.PaymentsFailed)}\nWaiting for reconciliation: {pending}";
        return new(first, last, true, days, top, pending, summary);
    }

    private async Task<TimeZoneInfo> Zone(CancellationToken ct) => TimeZoneInfo.FindSystemTimeZoneById(await db.Restaurants.AsNoTracking().Select(x => x.TimeZone).FirstOrDefaultAsync(ct) ?? "Africa/Accra");
    private DateOnly Today(TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
    private static (DateTimeOffset Start, DateTimeOffset End) Bounds(DateOnly day, TimeZoneInfo zone)
    {
        DateTimeOffset At(DateOnly x) { var local = x.ToDateTime(TimeOnly.MinValue); return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime(); }
        return (At(day), At(day.AddDays(1)));
    }
}
