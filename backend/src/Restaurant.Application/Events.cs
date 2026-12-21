namespace Restaurant.Application;

/// <summary>Source is notification, payment or whatsapp.</summary>
public sealed record EventDto(Guid Id, string Source, string Type, string State, int Attempts, string? Error, DateTimeOffset CreatedAt);

public interface IEventService
{
    Task<IReadOnlyList<EventDto>> NeedingAttention(CancellationToken ct);
    Task Retry(Guid id, CancellationToken ct);
}

public sealed record RecentChangeDto(Guid OrderId, string OrderNumber, string From, string To, string? ChangedBy, DateTimeOffset At);
/// <summary>Revenue is null for roles that may not see money.</summary>
public sealed record OverviewDto(int OrdersToday, int AwaitingPayment, int PaymentsUnderReview, int InKitchen, int CompletedToday, int HandoffsWaiting,
    int NeedsAttention, long? RevenueTodayMinor, IReadOnlyList<RecentChangeDto> Recent);
public sealed record ReportDayDto(DateOnly Day, int Orders, int Completed, int Cancelled, int PaymentsVerified, int PaymentsFailed, long RevenueMinor, long RefundedMinor);
public sealed record TopItemDto(string Name, int Quantity, long TotalMinor);
public sealed record ReportDto(DateOnly From, DateOnly To, bool TestPayments, IReadOnlyList<ReportDayDto> Days, IReadOnlyList<TopItemDto> TopItems, int PendingReconciliation, string Summary);

public interface IReportService
{
    Task<OverviewDto> Overview(bool includeRevenue, CancellationToken ct);
    Task<ReportDto> Report(DateOnly? from, DateOnly? to, CancellationToken ct);
}
