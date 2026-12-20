using Restaurant.Application;

namespace Restaurant.API;

/// <summary>Lets a request start the background work at once instead of waiting for the next interval.</summary>
public sealed class MaintenanceSignal
{
    private readonly SemaphoreSlim signal = new(0, 1);
    public void Wake() { try { signal.Release(); } catch (SemaphoreFullException) { /* A run is already requested. */ } }
    public Task Wait(TimeSpan timeout, CancellationToken ct) => signal.WaitAsync(timeout, ct);
}

/// <summary>
/// Runs the durable background work while this instance is awake. A sleeping free instance does nothing,
/// so n8n's recovery workflow also calls the same work through the internal endpoint.
/// </summary>
public sealed class MaintenanceWorker(IServiceScopeFactory scopes, MaintenanceSignal signal, IConfiguration config, ILogger<MaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Worker:Enabled", true)) return;
        // A longer interval lets a free Neon database go to sleep between checks.
        var interval = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Worker:IntervalSeconds", 60), 5, 3600));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await signal.Wait(interval, stoppingToken);
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IMaintenanceService>().Run(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Background maintenance failed ({Type}).", ex.GetType().Name); }
        }
    }
}
