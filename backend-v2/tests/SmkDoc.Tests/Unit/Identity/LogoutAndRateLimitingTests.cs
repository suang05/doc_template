using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.Logout;
using Xunit;

namespace SmkDoc.Tests.Unit.Identity;

public sealed class LogoutAndRateLimitingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task LogoutCommandHandler_Should_Not_Revoke_Another_Users_Refresh_Token_Family()
    {
        var ownerUserId = Guid.CreateVersion7();
        var attackerUserId = Guid.CreateVersion7();
        var familyId = Guid.CreateVersion7();

        var tokenIssuer = Substitute.For<ITokenIssuer>();
        tokenIssuer.HashRefreshToken("stolen-refresh-token").Returns("hashed-token");

        var store = Substitute.For<IRefreshTokenStore>();
        store.FindByTokenHashAsync("hashed-token", Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenRecord
            {
                Id = Guid.CreateVersion7(),
                UserId = ownerUserId,
                FamilyId = familyId,
                ExpiresAt = Now.AddDays(7),
                RevokedAt = null,
            });

        var handler = new LogoutCommandHandler(
            tokenIssuer,
            store,
            new FakeTimeProvider(Now),
            NullLogger<LogoutCommandHandler>.Instance);

        // Cross-user logout attempt MUST NOT revoke owner's token family
        await handler.Handle(new LogoutCommand(attackerUserId, "stolen-refresh-token"), CancellationToken.None);
        await store.DidNotReceive().RevokeFamilyAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());

        // Owner logout attempt MUST revoke owner's token family
        await handler.Handle(new LogoutCommand(ownerUserId, "stolen-refresh-token"), CancellationToken.None);
        await store.Received(1).RevokeFamilyAsync(familyId, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RateLimitingMiddleware_Should_Return_Rfc9457_429_With_RetryAfter_When_Denied()
    {
        var nextCalled = false;
        var middleware = new RateLimitingMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<RateLimitingMiddleware>.Instance);

        var evaluator = new StubRateLimitEvaluator(new RateLimitDecision(Allowed: false, RetryAfterSeconds: 42));

        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/auth/login";
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.5");
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new RateLimitPolicyAttribute(RateLimitPolicies.AuthLogin, 10, 60)),
            "Identity_Login"));

        await middleware.InvokeAsync(context, evaluator);

        Assert.False(nextCalled);
        Assert.Equal(RateLimitPolicies.AuthLogin, evaluator.LastPolicyName);
        Assert.Equal("203.0.113.5", evaluator.LastPartitionKey);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("42", context.Response.Headers.RetryAfter.ToString());
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("RATE_LIMIT_EXCEEDED", doc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task RateLimitingMiddleware_Should_Partition_Authenticated_DataPlane_By_Tenant_And_Ignore_TenantHeader_On_Anonymous()
    {
        var middleware = new RateLimitingMiddleware(
            _ => Task.CompletedTask,
            NullLogger<RateLimitingMiddleware>.Instance);

        var evaluator = new StubRateLimitEvaluator(new RateLimitDecision(Allowed: true, RetryAfterSeconds: 0));
        var tenantId = Guid.CreateVersion7();

        // 1. Authenticated Data-Plane upload behind shared BFF IP -> partitioned per tenant + IP
        var authContext = new DefaultHttpContext();
        authContext.Request.Path = "/api/v1/templates";
        authContext.Request.Headers["Tenant-Id"] = tenantId.ToString("D");
        authContext.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.10");
        authContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new RateLimitPolicyAttribute("authoring-upload", 30, 60)),
            "Authoring_CreateTemplate"));

        await middleware.InvokeAsync(authContext, evaluator);
        Assert.Equal($"tenant:{tenantId:D}:ip:10.0.0.10", evaluator.LastPartitionKey);

        // 2. Anonymous login endpoint with spoofed Tenant-Id header -> strictly IP-only (no bypass)
        var anonContext = new DefaultHttpContext();
        anonContext.Request.Path = "/api/v1/auth/login";
        anonContext.Request.Headers["Tenant-Id"] = Guid.CreateVersion7().ToString("D");
        anonContext.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        anonContext.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(
                new AllowAnonymousAttribute(),
                new RateLimitPolicyAttribute(RateLimitPolicies.AuthLogin, 10, 60)),
            "Identity_Login"));

        await middleware.InvokeAsync(anonContext, evaluator);
        Assert.Equal("203.0.113.9", evaluator.LastPartitionKey);
    }

    private sealed class StubRateLimitEvaluator(RateLimitDecision decision) : IRateLimitPolicyEvaluator
    {
        public string? LastPolicyName { get; private set; }

        public string? LastPartitionKey { get; private set; }

        public ValueTask<RateLimitDecision> EvaluateAsync(
            string policyName,
            string partitionKey,
            int permitLimit,
            TimeSpan window,
            CancellationToken ct)
        {
            LastPolicyName = policyName;
            LastPartitionKey = partitionKey;
            return ValueTask.FromResult(decision);
        }
    }
}
