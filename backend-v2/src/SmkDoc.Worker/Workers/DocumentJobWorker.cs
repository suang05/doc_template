using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.ProcessClaimedDocumentJob;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Observability;

namespace SmkDoc.Worker.Workers;

public sealed class DocumentJobWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    TimeProvider timeProvider,
    ILogger<DocumentJobWorker> logger) : BackgroundService
{
    private readonly string _workerId = $"worker:{Environment.MachineName}:{Environment.ProcessId}";
    private readonly SemaphoreSlim _concurrencyGate = new(Math.Clamp(workerOptions.Value.MaxConcurrentJobs, 1, 64));

    internal int AvailablePermits => _concurrencyGate.CurrentCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var leaseDuration = TimeSpan.FromSeconds(Math.Clamp(workerOptions.Value.LeaseDurationSeconds, 15, 300));
        var activeTasks = new List<Task>();

        WorkerLogEvents.RoleStarted(logger, "BatchJobProcessor", _workerId);

        while (!stoppingToken.IsCancellationRequested)
        {
            var acquired = false;
            try
            {
                await _concurrencyGate.WaitAsync(stoppingToken);
                acquired = true;

                ClaimedJob? claimed;
                await using (var claimScope = scopeFactory.CreateAsyncScope())
                {
                    var queue = claimScope.ServiceProvider.GetRequiredService<IDocumentJobQueue>();
                    claimed = await queue.TryClaimNextAsync(_workerId, leaseDuration, stoppingToken);
                }

                if (claimed is null)
                {
                    _concurrencyGate.Release();
                    acquired = false;
                    await Task.Delay(TimeSpan.FromMilliseconds(500), timeProvider, stoppingToken);
                    continue;
                }

                PlatformTelemetry.QueueJobsClaimed.Add(1);
                activeTasks.Add(RunClaimedJobAsync(claimed, leaseDuration, stoppingToken));
                acquired = false; // Ownership transferred to RunClaimedJobAsync's finally block.
                activeTasks.RemoveAll(t => t.IsCompleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                if (acquired)
                {
                    _concurrencyGate.Release();
                }

                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (acquired)
                {
                    _concurrencyGate.Release();
                }

                WorkerLogEvents.LoopFailed(logger, "BatchJobProcessor", ex);
                await Task.Delay(TimeSpan.FromSeconds(2), timeProvider, stoppingToken);
            }
        }

        if (activeTasks.Count > 0)
        {
            await Task.WhenAll(activeTasks);
        }
    }

    public override void Dispose()
    {
        _concurrencyGate.Dispose();
        base.Dispose();
    }

    private async Task RunClaimedJobAsync(ClaimedJob claimed, TimeSpan leaseDuration, CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>()
                .BeginTenantScope((TenantId)claimed.TenantId, _workerId, ActorType.System);

            await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new ProcessClaimedDocumentJobCommand(claimed.JobId, _workerId, leaseDuration), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Graceful shutdown; lease expires naturally for re-claim.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            WorkerLogEvents.LoopFailed(logger, "BatchJobProcessor.JobExecution", ex);
        }
        finally
        {
            _concurrencyGate.Release();
        }
    }
}
