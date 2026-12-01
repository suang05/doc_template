using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;

namespace SmkDoc.Infrastructure.Security;

public sealed class AsyncLocalTenantContext : ITenantContext, ITenantScope
{
    private static readonly AsyncLocal<TenantState?> CurrentState = new();

    public bool IsControlPlane => CurrentState.Value?.IsControlPlane ?? false;

    public string CallerIdentity => CurrentState.Value?.CallerIdentity ?? "system";

    public ActorType ActorType => CurrentState.Value?.ActorType ?? ActorType.System;

    public Guid? ActorId => CurrentState.Value?.ActorId;

    public TenantId GetRequiredTenantId() =>
        CurrentState.Value?.TenantId ?? throw TenantContextNotResolvedException.MissingDataPlaneTenant();

    public TenantId? TryGetTenantId() => CurrentState.Value?.TenantId;

    public IDisposable BeginTenantScope(
        TenantId tenantId,
        string callerIdentity,
        ActorType actorType,
        Guid? actorId = null)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new TenantState(tenantId, false, callerIdentity, actorType, actorId);
        return new ScopeHandle(previous);
    }

    public IDisposable BeginControlPlaneScope(
        string callerIdentity,
        ActorType actorType,
        Guid? actorId = null)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new TenantState(null, true, callerIdentity, actorType, actorId);
        return new ScopeHandle(previous);
    }

    private sealed record TenantState(
        TenantId? TenantId,
        bool IsControlPlane,
        string CallerIdentity,
        ActorType ActorType,
        Guid? ActorId);

    private sealed class ScopeHandle(TenantState? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CurrentState.Value = previous;
        }
    }
}
