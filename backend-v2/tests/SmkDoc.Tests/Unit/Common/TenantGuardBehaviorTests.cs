using SmkDoc.Application.Common.Behaviors;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Security;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class TenantGuardBehaviorTests
{
    [Fact]
    public async Task Handle_DataPlaneRequestWithoutTenant_ThrowsTenantContextNotResolvedException()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var behavior = new TenantGuardBehavior<TenantRequest, string>(tenantContext);

        await Assert.ThrowsAsync<TenantContextNotResolvedException>(() =>
            behavior.Handle(new TenantRequest(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_DataPlaneRequestWithActiveTenantScope_InvokesNext()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var behavior = new TenantGuardBehavior<TenantRequest, string>(tenantContext);

        using var scope = tenantContext.BeginTenantScope(TenantId.New(), "api:test", ActorType.ApiKey);
        var result = await behavior.Handle(new TenantRequest(), () => Task.FromResult("ok"), CancellationToken.None);

        Assert.Equal("ok", result);
    }

    [Fact]
    public async Task Handle_ControlPlaneRequestWithoutControlPlaneScope_Throws()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var behavior = new TenantGuardBehavior<ControlPlaneRequest, string>(tenantContext);

        using var scope = tenantContext.BeginTenantScope(TenantId.New(), "user:1", ActorType.User);
        await Assert.ThrowsAsync<TenantContextNotResolvedException>(() =>
            behavior.Handle(new ControlPlaneRequest(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_AllowAnonymousTenantRequest_PassesWithoutTenant()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var behavior = new TenantGuardBehavior<AnonymousRequest, string>(tenantContext);

        var result = await behavior.Handle(new AnonymousRequest(), () => Task.FromResult("ok"), CancellationToken.None);

        Assert.Equal("ok", result);
    }

    private sealed record TenantRequest;

    [ControlPlaneRequest]
    private sealed record ControlPlaneRequest;

    [AllowAnonymousTenant]
    private sealed record AnonymousRequest;
}
