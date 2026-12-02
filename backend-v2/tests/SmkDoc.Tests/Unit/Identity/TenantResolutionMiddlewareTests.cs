using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using Xunit;

namespace SmkDoc.Tests.Unit.Identity;

public sealed class TenantResolutionMiddlewareTests
{
    [Fact]
    public async Task DataPlane_Without_TenantHeader_Should_Throw_BadRequest_TenantContextRequired()
    {
        var userId = Guid.CreateVersion7();
        var middleware = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
        var httpContext = CreatePortalContext("/api/v1/api-keys", userId, "User");

        var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
            middleware.InvokeAsync(
                httpContext,
                Substitute.For<IRequestTenantBinder>(),
                Substitute.For<IUserMembershipReader>(),
                Substitute.For<ITenantStatusReader>(),
                CreateActiveUserStatusReader(userId, "User")));

        Assert.Equal(ErrorCodes.TenantContextRequired, ex.ErrorCode);
    }

    [Fact]
    public async Task ApiKey_With_Mismatched_TenantHeader_Should_Throw_TenantContextMismatch()
    {
        var keyTenantId = Guid.CreateVersion7();
        var otherTenantId = Guid.CreateVersion7();
        var middleware = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
        var httpContext = CreateApiKeyContext("/api/v1/documents", "POST", keyTenantId, "ReadWrite");
        httpContext.Request.Headers["Tenant-Id"] = otherTenantId.ToString("D");

        var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
            middleware.InvokeAsync(
                httpContext,
                Substitute.For<IRequestTenantBinder>(),
                Substitute.For<IUserMembershipReader>(),
                Substitute.For<ITenantStatusReader>(),
                Substitute.For<IUserStatusReader>()));

        Assert.Equal(ErrorCodes.TenantContextMismatch, ex.ErrorCode);
    }

    [Theory]
    [InlineData("POST", "/api/v1/documents", false)]
    [InlineData("DELETE", "/api/v1/templates/0195f3e0-7c1a-7000-8000-000000000010", false)]
    [InlineData("GET", "/api/v1/templates", true)]
    [InlineData("POST", "/api/v1/documents/preview", true)]
    [InlineData("POST", "/api/v1/templates/0195f3e0-7c1a-7000-8000-000000000010/validate-payload", true)]
    public async Task ReadOnly_ApiKey_Should_Only_Allow_Safe_Verbs_Preview_And_Validate(
        string method,
        string path,
        bool shouldAllow)
    {
        var tenantId = Guid.CreateVersion7();
        var nextCalled = false;
        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<TenantResolutionMiddleware>.Instance);

        var binder = Substitute.For<IRequestTenantBinder>();
        binder.BeginApiKeyTenantScope(tenantId, Arg.Any<string>(), Arg.Any<Guid>())
            .Returns(Substitute.For<IDisposable>());

        var statusReader = Substitute.For<ITenantStatusReader>();
        statusReader.GetStatusAsync(tenantId, Arg.Any<CancellationToken>()).Returns("Active");

        var httpContext = CreateApiKeyContext(path, method, tenantId, "ReadOnly");
        httpContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");

        if (shouldAllow)
        {
            await middleware.InvokeAsync(
                httpContext,
                binder,
                Substitute.For<IUserMembershipReader>(),
                statusReader,
                Substitute.For<IUserStatusReader>());
            Assert.True(nextCalled);
        }
        else
        {
            var ex = await Assert.ThrowsAsync<ForbiddenException>(() =>
                middleware.InvokeAsync(
                    httpContext,
                    binder,
                    Substitute.For<IUserMembershipReader>(),
                    statusReader,
                    Substitute.For<IUserStatusReader>()));
            Assert.Equal(ErrorCodes.InsufficientKeyScope, ex.ErrorCode);
            Assert.False(nextCalled);
        }
    }

    [Fact]
    public async Task Portal_NonMember_Should_Throw_404_AntiEnumeration()
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var middleware = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);

        var membershipReader = Substitute.For<IUserMembershipReader>();
        membershipReader.GetUserTenantRoleAsync(userId, tenantId, Arg.Any<CancellationToken>())
            .Returns((string?)null);

        var httpContext = CreatePortalContext("/api/v1/users", userId, "User");
        httpContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");

        var ex = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            middleware.InvokeAsync(
                httpContext,
                Substitute.For<IRequestTenantBinder>(),
                membershipReader,
                Substitute.For<ITenantStatusReader>(),
                CreateActiveUserStatusReader(userId, "User")));

        Assert.Equal(ErrorCodes.NotFound, ex.ErrorCode);
    }

    [Fact]
    public async Task Suspended_Tenant_Should_Return_403_TenantSuspended()
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var middleware = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);

        var membershipReader = Substitute.For<IUserMembershipReader>();
        membershipReader.GetUserTenantRoleAsync(userId, tenantId, Arg.Any<CancellationToken>()).Returns("Admin");

        var statusReader = Substitute.For<ITenantStatusReader>();
        statusReader.GetStatusAsync(tenantId, Arg.Any<CancellationToken>()).Returns("Suspended");

        var httpContext = CreatePortalContext("/api/v1/users", userId, "User");
        httpContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");

        var ex = await Assert.ThrowsAsync<ForbiddenException>(() =>
            middleware.InvokeAsync(
                httpContext,
                Substitute.For<IRequestTenantBinder>(),
                membershipReader,
                statusReader,
                CreateActiveUserStatusReader(userId, "User")));

        Assert.Equal(ErrorCodes.TenantSuspended, ex.ErrorCode);
    }

    [Theory]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/api/v1/management/tenants")]
    [InlineData("/api/v1/api-keys")]
    public async Task Inactive_Portal_User_Should_Fail_Immediately_With_Unauthorized(string path)
    {
        var userId = Guid.CreateVersion7();
        var middleware = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);

        var userStatusReader = Substitute.For<IUserStatusReader>();
        userStatusReader.GetStatusAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserStatusRecord(IsActive: false, SystemRole: "SuperAdmin"));

        var httpContext = CreatePortalContext(path, userId, "SuperAdmin");
        httpContext.Request.Headers["Tenant-Id"] = Guid.CreateVersion7().ToString("D");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            middleware.InvokeAsync(
                httpContext,
                Substitute.For<IRequestTenantBinder>(),
                Substitute.For<IUserMembershipReader>(),
                Substitute.For<ITenantStatusReader>(),
                userStatusReader));
    }

    [Fact]
    public async Task Valid_Portal_Member_Should_Bind_TenantScope_And_Add_TenantRole_Claim()
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var roleVisibleInNext = false;

        var middleware = new TenantResolutionMiddleware(
            ctx =>
            {
                roleVisibleInNext = ctx.User.IsInRole("Admin");
                return Task.CompletedTask;
            },
            NullLogger<TenantResolutionMiddleware>.Instance);

        var scope = Substitute.For<IDisposable>();
        var binder = Substitute.For<IRequestTenantBinder>();
        binder.BeginUserTenantScope(tenantId, "user:alice@acme.example", userId).Returns(scope);

        var membershipReader = Substitute.For<IUserMembershipReader>();
        membershipReader.GetUserTenantRoleAsync(userId, tenantId, Arg.Any<CancellationToken>()).Returns("Admin");

        var statusReader = Substitute.For<ITenantStatusReader>();
        statusReader.GetStatusAsync(tenantId, Arg.Any<CancellationToken>()).Returns("Active");

        var httpContext = CreatePortalContext("/api/v1/api-keys", userId, "User");
        httpContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");

        await middleware.InvokeAsync(
            httpContext,
            binder,
            membershipReader,
            statusReader,
            CreateActiveUserStatusReader(userId, "User"));

        Assert.True(roleVisibleInNext);
        binder.Received(1).BeginUserTenantScope(tenantId, "user:alice@acme.example", userId);
        scope.Received(1).Dispose();
    }

    [Fact]
    public async Task SuperAdmin_On_ControlPlane_Should_Bind_ControlPlaneScope_Without_TenantHeader()
    {
        var userId = Guid.CreateVersion7();
        var nextCalled = false;
        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<TenantResolutionMiddleware>.Instance);

        var scope = Substitute.For<IDisposable>();
        var binder = Substitute.For<IRequestTenantBinder>();
        binder.BeginSuperAdminControlPlaneScope("user:alice@acme.example", userId).Returns(scope);

        var httpContext = CreatePortalContext("/api/v1/management/tenants", userId, "SuperAdmin");

        await middleware.InvokeAsync(
            httpContext,
            binder,
            Substitute.For<IUserMembershipReader>(),
            Substitute.For<ITenantStatusReader>(),
            CreateActiveUserStatusReader(userId, "SuperAdmin"));

        Assert.True(nextCalled);
        binder.Received(1).BeginSuperAdminControlPlaneScope("user:alice@acme.example", userId);
        scope.Received(1).Dispose();
    }

    [Fact]
    public async Task SuperAdmin_On_DataPlane_Should_Bind_SuperAdminTenantScope()
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var nextCalled = false;
        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<TenantResolutionMiddleware>.Instance);

        var scope = Substitute.For<IDisposable>();
        var binder = Substitute.For<IRequestTenantBinder>();
        binder.BeginSuperAdminTenantScope(tenantId, "user:alice@acme.example", userId).Returns(scope);

        var statusReader = Substitute.For<ITenantStatusReader>();
        statusReader.GetStatusAsync(tenantId, Arg.Any<CancellationToken>()).Returns("Active");

        var httpContext = CreatePortalContext("/api/v1/api-keys", userId, "SuperAdmin");
        httpContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");

        await middleware.InvokeAsync(
            httpContext,
            binder,
            Substitute.For<IUserMembershipReader>(),
            statusReader,
            CreateActiveUserStatusReader(userId, "SuperAdmin"));

        Assert.True(nextCalled);
        binder.Received(1).BeginSuperAdminTenantScope(tenantId, "user:alice@acme.example", userId);
        scope.Received(1).Dispose();
    }

    private static IUserStatusReader CreateActiveUserStatusReader(Guid userId, string systemRole)
    {
        var reader = Substitute.For<IUserStatusReader>();
        reader.GetStatusAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserStatusRecord(IsActive: true, SystemRole: systemRole));
        return reader;
    }

    private static DefaultHttpContext CreatePortalContext(string path, Guid userId, string systemRole)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = "GET";
        Claim[] claims =
        [
            new("sub", userId.ToString("D")),
            new("email", "alice@acme.example"),
            new(AuthClaimTypes.AuthChannel, AuthClaimTypes.PortalJwtChannel),
            new(AuthClaimTypes.SystemRole, systemRole),
            new(ClaimTypes.Role, systemRole),
        ];
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, AuthClaimTypes.BearerScheme));
        return context;
    }

    private static DefaultHttpContext CreateApiKeyContext(string path, string method, Guid tenantId, string scope)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        Claim[] claims =
        [
            new(AuthClaimTypes.AuthChannel, AuthClaimTypes.ApiKeyChannel),
            new(AuthClaimTypes.ApiKeyId, Guid.CreateVersion7().ToString("D")),
            new(AuthClaimTypes.ApiKeyTenantId, tenantId.ToString("D")),
            new(AuthClaimTypes.ApiKeyPrefix, "AbCdEf123456"),
            new(AuthClaimTypes.ApiKeyScope, scope),
        ];
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, AuthClaimTypes.ApiKeyScheme));
        return context;
    }
}
