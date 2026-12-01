using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Security;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class AsyncLocalTenantContextTests
{
    [Fact]
    public void BeginTenantScope_NestedScopes_RestoresOuterTenantOnDispose()
    {
        var context = new AsyncLocalTenantContext();
        var outerTenant = TenantId.New();
        var innerTenant = TenantId.New();

        using (context.BeginTenantScope(outerTenant, "user:outer", ActorType.User))
        {
            Assert.Equal(outerTenant, context.GetRequiredTenantId());
            Assert.False(context.IsControlPlane);

            using (context.BeginTenantScope(innerTenant, "api:inner", ActorType.ApiKey))
            {
                Assert.Equal(innerTenant, context.GetRequiredTenantId());
                Assert.Equal("api:inner", context.CallerIdentity);
                Assert.Equal(ActorType.ApiKey, context.ActorType);
            }

            Assert.Equal(outerTenant, context.GetRequiredTenantId());
            Assert.Equal("user:outer", context.CallerIdentity);
        }

        Assert.Null(context.TryGetTenantId());
        Assert.Throws<TenantContextNotResolvedException>(() => context.GetRequiredTenantId());
    }

    [Fact]
    public void BeginControlPlaneScope_SetsControlPlaneWithoutTenantIdAndRestoresOnDispose()
    {
        var context = new AsyncLocalTenantContext();
        var adminId = Guid.CreateVersion7();

        using (context.BeginControlPlaneScope("superadmin:root", ActorType.SuperAdmin, adminId))
        {
            Assert.True(context.IsControlPlane);
            Assert.Null(context.TryGetTenantId());
            Assert.Equal(adminId, context.ActorId);
            Assert.Equal(ActorType.SuperAdmin, context.ActorType);
        }

        Assert.False(context.IsControlPlane);
    }
}
