using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Features.Identity.Login;
using SmkDoc.Application.Features.Identity.Logout;
using SmkDoc.Application.Features.Identity.RefreshToken;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence.Auth;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Identity;

[Collection("PostgresIntegration")]
public sealed class RefreshTokenRotationTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Refresh_Should_Rotate_And_Reuse_Of_Revoked_Token_Should_Revoke_Entire_Family()
    {
        var now = DateTimeOffset.UtcNow;
        var hasher = new BcryptPasswordHasher();
        var tokenIssuer = new JwtTokenIssuer(
            Options.Create(new AuthOptions
            {
                JwtIssuer = "smk-doc-server",
                JwtAudience = "smk-doc-portal",
                JwtSigningKey = new string('s', 48),
                ApiKeyHmacPepper = new string('p', 40),
                AccessTokenMinutes = 15,
                RefreshTokenDays = 7,
            }),
            TimeProvider.System);

        var tenantContext = new AsyncLocalTenantContext();
        using (tenantContext.BeginControlPlaneScope("system:test", ActorType.System))
        {
            await using var seedDb = fixture.CreateAppDbContext(tenantContext);
            var user = User.Create(
                EmailAddress.Create("portal@smk.local"),
                hasher.Hash("SuperSecret123!"),
                "Portal Admin",
                SystemRole.SuperAdmin,
                now);
            seedDb.Users.Add(user);
            await seedDb.SaveChangesAsync();
        }

        await using var db = fixture.CreateAppDbContext(tenantContext);
        var userRepo = new UserRepository(db);
        var refreshStore = new PostgresRefreshTokenStore(fixture.AppDataSource, TimeProvider.System);

        // 1. Login -> issues refresh token T1
        var loginHandler = new LoginCommandHandler(userRepo, hasher, tokenIssuer, refreshStore);
        var initial = await loginHandler.Handle(new LoginCommand("portal@smk.local", "SuperSecret123!"), CancellationToken.None);
        Assert.NotEmpty(initial.AccessToken);
        Assert.NotEmpty(initial.RefreshToken);

        // 2. Refresh with T1 -> rotates to T2
        var refreshHandler = new RefreshTokenCommandHandler(userRepo, tokenIssuer, refreshStore, TimeProvider.System);
        var rotated = await refreshHandler.Handle(new RefreshTokenCommand(initial.RefreshToken), CancellationToken.None);
        Assert.NotEqual(initial.RefreshToken, rotated.RefreshToken);

        // 3. Replay revoked T1 -> Reuse Detection MUST throw 401 AND revoke entire family (including T2!)
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            refreshHandler.Handle(new RefreshTokenCommand(initial.RefreshToken), CancellationToken.None));

        // 4. Subsequent attempt using T2 MUST now ALSO fail with 401 because the family was revoked
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            refreshHandler.Handle(new RefreshTokenCommand(rotated.RefreshToken), CancellationToken.None));
    }

    [Fact]
    public async Task Logout_Should_Revoke_Active_Refresh_Token_Family()
    {
        var now = DateTimeOffset.UtcNow;
        var hasher = new BcryptPasswordHasher();
        var tokenIssuer = new JwtTokenIssuer(
            Options.Create(new AuthOptions
            {
                JwtIssuer = "smk-doc-server",
                JwtAudience = "smk-doc-portal",
                JwtSigningKey = new string('s', 48),
                ApiKeyHmacPepper = new string('p', 40),
            }),
            TimeProvider.System);

        var logoutUserId = Guid.Empty;
        var tenantContext = new AsyncLocalTenantContext();
        using (tenantContext.BeginControlPlaneScope("system:test", ActorType.System))
        {
            await using var seedDb = fixture.CreateAppDbContext(tenantContext);
            var seeded = User.Create(
                EmailAddress.Create("logout@smk.local"),
                hasher.Hash("LogoutPass123!"),
                "Logout User",
                SystemRole.User,
                now);
            logoutUserId = seeded.Id.Value;
            seedDb.Users.Add(seeded);
            await seedDb.SaveChangesAsync();
        }

        await using var db = fixture.CreateAppDbContext(tenantContext);
        var userRepo = new UserRepository(db);
        var refreshStore = new PostgresRefreshTokenStore(fixture.AppDataSource, TimeProvider.System);

        var loginHandler = new LoginCommandHandler(userRepo, hasher, tokenIssuer, refreshStore);
        var tokens = await loginHandler.Handle(new LoginCommand("logout@smk.local", "LogoutPass123!"), CancellationToken.None);

        var logoutHandler = new LogoutCommandHandler(
            tokenIssuer,
            refreshStore,
            TimeProvider.System,
            NullLogger<LogoutCommandHandler>.Instance);
        await logoutHandler.Handle(new LogoutCommand(logoutUserId, tokens.RefreshToken), CancellationToken.None);

        var refreshHandler = new RefreshTokenCommandHandler(userRepo, tokenIssuer, refreshStore, TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            refreshHandler.Handle(new RefreshTokenCommand(tokens.RefreshToken), CancellationToken.None));
    }

    [Fact]
    public async Task Concurrent_Refresh_Replay_Should_Detect_Race_And_Revoke_Entire_Family()
    {
        var now = DateTimeOffset.UtcNow;
        var hasher = new BcryptPasswordHasher();
        var tokenIssuer = new JwtTokenIssuer(
            Options.Create(new AuthOptions
            {
                JwtIssuer = "smk-doc-server",
                JwtAudience = "smk-doc-portal",
                JwtSigningKey = new string('s', 48),
                ApiKeyHmacPepper = new string('p', 40),
            }),
            TimeProvider.System);

        var tenantContext = new AsyncLocalTenantContext();
        using (tenantContext.BeginControlPlaneScope("system:test", ActorType.System))
        {
            await using var seedDb = fixture.CreateAppDbContext(tenantContext);
            seedDb.Users.Add(User.Create(
                EmailAddress.Create("race@smk.local"),
                hasher.Hash("RacePassword123!"),
                "Race User",
                SystemRole.User,
                now));
            await seedDb.SaveChangesAsync();
        }

        string initialRefresh;
        await using (var loginDb = fixture.CreateAppDbContext(tenantContext))
        {
            var loginHandler = new LoginCommandHandler(
                new UserRepository(loginDb),
                hasher,
                tokenIssuer,
                new PostgresRefreshTokenStore(fixture.AppDataSource, TimeProvider.System));
            var tokens = await loginHandler.Handle(new LoginCommand("race@smk.local", "RacePassword123!"), CancellationToken.None);
            initialRefresh = tokens.RefreshToken;
        }

        // Fire two concurrent refresh attempts using the exact same token on independent DbContexts
        async Task<(bool Succeeded, string? NextToken)> AttemptRefreshAsync()
        {
            await using var reqDb = fixture.CreateAppDbContext(new AsyncLocalTenantContext());
            var handler = new RefreshTokenCommandHandler(
                new UserRepository(reqDb),
                tokenIssuer,
                new PostgresRefreshTokenStore(fixture.AppDataSource, TimeProvider.System),
                TimeProvider.System);
            try
            {
                var result = await handler.Handle(new RefreshTokenCommand(initialRefresh), CancellationToken.None);
                return (true, result.RefreshToken);
            }
            catch (UnauthorizedAccessException)
            {
                return (false, null);
            }
        }

        var results = await Task.WhenAll(AttemptRefreshAsync(), AttemptRefreshAsync());
        Assert.Contains(results, r => !r.Succeeded);

        // Even if one attempt completed before reuse detection fired, the loser's family revocation MUST invalidate any issued successor
        foreach (var winningToken in results.Where(r => r.Succeeded && r.NextToken is not null).Select(r => r.NextToken!))
        {
            await using var verifyDb = fixture.CreateAppDbContext(new AsyncLocalTenantContext());
            var verifyHandler = new RefreshTokenCommandHandler(
                new UserRepository(verifyDb),
                tokenIssuer,
                new PostgresRefreshTokenStore(fixture.AppDataSource, TimeProvider.System),
                TimeProvider.System);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                verifyHandler.Handle(new RefreshTokenCommand(winningToken), CancellationToken.None));
        }
    }
}
