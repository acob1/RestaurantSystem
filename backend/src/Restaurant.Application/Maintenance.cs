namespace Restaurant.Application;

public sealed record MaintenanceReport(int WebhooksHandled, int PaymentsChecked, int OrdersExpired, int NotificationsSent, int RecordsCleaned, int NeedsAttention);

public interface IMaintenanceService
{
    /// <summary>Does a bounded amount of outstanding work. Every step is safe to repeat or to run twice at once.</summary>
    Task<MaintenanceReport> Run(CancellationToken ct);
}
