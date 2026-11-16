using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// Runs <see cref="RawDataOrphanCleaner"/> shortly after startup and then on a fixed interval.
/// </summary>
/// <remarks>
/// A failed run is logged and retried at the next interval; it never stops the host.
/// </remarks>
public sealed class RawDataOrphanCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptions<RawDataOrphanCleanupOptions> options,
    TimeProvider clock,
    ILogger<RawDataOrphanCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Raw data orphan cleanup is disabled.");
            return;
        }

        try
        {
            await Task.Delay(settings.InitialDelay, clock, stoppingToken);
            using var timer = new PeriodicTimer(settings.Interval, clock);
            do
            {
                await RunOnceAsync(settings.Interval, stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown.
        }
    }

    private async Task RunOnceAsync(TimeSpan interval, CancellationToken stoppingToken)
    {
        try
        {
            // The cleaner uses the scoped DbContext, so each run gets its own scope.
            await using var scope = scopeFactory.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<RawDataOrphanCleaner>().CleanUpAsync(stoppingToken);
            logger.LogInformation(
                "Raw data orphan cleanup checked {Checked} blobs, deleted {Deleted} orphans and failed to delete {Failed}. Next run in {Interval}.",
                result.Checked,
                result.Deleted,
                result.Failed,
                interval);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Raw data orphan cleanup failed. Next run in {Interval}.", interval);
        }
    }
}
