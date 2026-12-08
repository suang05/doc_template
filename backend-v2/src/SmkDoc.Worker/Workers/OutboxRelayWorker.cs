using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Messaging;
using SmkDoc.Infrastructure.Observability;

namespace SmkDoc.Worker.Workers;

public sealed class OutboxRelayWorker(
    IServiceScopeFactory scopeFactory,
    PostgresOutboxClaimStore claimStore,
    TimeProvider timeProvider,
    ILogger<OutboxRelayWorker> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private readonly string _workerId = $"outbox:{Environment.MachineName}:{Environment.ProcessId}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        WorkerLogEvents.RoleStarted(logger, "OutboxRelay", _workerId);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var claimed = await claimStore.ClaimDueBatchAsync(BatchSize, stoppingToken);
                if (claimed.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), timeProvider, stoppingToken);
                    continue;
                }

                foreach (var message in claimed)
                {
                    await DispatchSingleAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                WorkerLogEvents.LoopFailed(logger, "OutboxRelay", ex);
                await Task.Delay(TimeSpan.FromSeconds(2), timeProvider, stoppingToken);
            }
        }
    }

    private async Task DispatchSingleAsync(OutboxClaimRecord message, CancellationToken ct)
    {
        var hasParent = ActivityContext.TryParse(message.TraceId, traceState: null, out var parentContext);
        using var activity = hasParent
            ? PlatformTelemetry.ActivitySource.StartActivity("OutboxRelay.Dispatch", ActivityKind.Consumer, parentContext)
            : PlatformTelemetry.ActivitySource.StartActivity("OutboxRelay.Dispatch", ActivityKind.Consumer);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            IDisposable? tenantHandle = null;
            if (message.TenantId is { } tid)
            {
                tenantHandle = scope.ServiceProvider.GetRequiredService<ITenantScope>()
                    .BeginTenantScope((TenantId)tid, _workerId, ActorType.System);
            }

            using (tenantHandle)
            {
                var bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
                await bus.PublishAsync(message.Id, message.EventType, message.PayloadJson, message.TraceId, ct);
            }

            await claimStore.MarkProcessedAsync(message.Id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            WorkerLogEvents.OutboxDeliveryFailed(logger, message.Id, message.EventType, message.AttemptCount + 1, ex);
            await claimStore.RecordFailureAsync(message.Id, message.AttemptCount, ex.Message, timeProvider.GetUtcNow(), CancellationToken.None);
        }
    }
}
