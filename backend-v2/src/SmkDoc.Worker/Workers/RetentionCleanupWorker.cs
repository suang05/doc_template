using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Worker.Workers;

public sealed class RetentionCleanupWorker(
    IServiceScopeFactory scopeFactory,
    IRetentionPurgeStore purgeStore,
    TimeProvider timeProvider,
    ILogger<RetentionCleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);
    private readonly string _workerId = $"retention:{Environment.MachineName}:{Environment.ProcessId}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        WorkerLogEvents.RoleStarted(logger, "RetentionCleanup", _workerId);
        using var timer = new PeriodicTimer(SweepInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var purged = await RunSweepAsync(stoppingToken);
                if (purged > 0)
                {
                    WorkerLogEvents.RetentionCycleCompleted(logger, purged);
                }

                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                WorkerLogEvents.LoopFailed(logger, "RetentionCleanup", ex);
                await Task.Delay(TimeSpan.FromSeconds(10), timeProvider, stoppingToken);
            }
        }
    }

    private async Task<int> RunSweepAsync(CancellationToken ct)
    {
        var total = await purgeStore.PurgeGlobalOutboxAsync(ct);

        IReadOnlyList<TenantRetentionPolicy> policies;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var reader = scope.ServiceProvider.GetRequiredService<ITenantRetentionReader>();
            policies = await reader.ListActiveRetentionPoliciesAsync(ct);
        }

        var now = timeProvider.GetUtcNow();
        foreach (var policy in policies)
        {
            total += await purgeStore.PurgeTenantExpiredRecordsAsync(policy.TenantId, policy.RetentionDays, now, ct);
        }

        return total;
    }
}
