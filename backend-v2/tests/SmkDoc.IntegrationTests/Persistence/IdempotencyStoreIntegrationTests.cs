using Microsoft.Extensions.Time.Testing;
using SmkDoc.Application.Common.Behaviors;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Persistence;

[Collection("PostgresIntegration")]
public sealed class IdempotencyStoreIntegrationTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    private const string Key = "idem-key-001";
    private const string FingerprintA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string FingerprintB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task EndToEnd_AcquireCommitReplayAndMismatch_EnforcesAtomicTx2Completion()
    {
        var tenantId = TenantId.New();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        var tenantContext = new AsyncLocalTenantContext();
        var store = new PostgresIdempotencyStore(fixture.AppDataSource, tenantContext, fakeTime);
        var scope = new IdempotencyScope(PlatformJsonOptions.Default);
        var behavior = new IdempotencyBehavior<TestCommand, TestResultDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);

        // 1. First call commits domain work + IdempotencyRecord(Completed) in 1 Tx2
        var first = await behavior.Handle(
            new TestCommand(Key, FingerprintA),
            async () =>
            {
                await using var db = fixture.CreateAppDbContext(tenantContext, fakeTime, scope);
                var dto = new TestResultDto("doc-100");
                db.AuditLogs.Add(AuditLog.Create(
                    new AuditLogEntry
                    {
                        TenantId = tenantId,
                        ActorType = ActorType.ApiKey,
                        CallerIdentity = "api:key-1",
                        Action = "Document.Generated",
                        ResourceType = "Document",
                        ResourceId = dto.DocumentId,
                    },
                    fakeTime.GetUtcNow()));
                scope.SetResponse(dto);
                await new UnitOfWork(db).CommitAsync(CancellationToken.None);
                return dto;
            },
            CancellationToken.None);

        Assert.Equal("doc-100", first.DocumentId);

        // 2. Identical retry replays stored DTO without running handler
        var handlerInvoked = false;
        var replayed = await behavior.Handle(
            new TestCommand(Key, FingerprintA),
            () =>
            {
                handlerInvoked = true;
                return Task.FromResult(new TestResultDto("should-not-run"));
            },
            CancellationToken.None);

        Assert.False(handlerInvoked);
        Assert.Equal("doc-100", replayed.DocumentId);

        // 3. Different fingerprint with same key throws 422 IDEMPOTENCY_KEY_REUSED
        var mismatchEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            behavior.Handle(
                new TestCommand(Key, FingerprintB),
                () => Task.FromResult(new TestResultDto("never")),
                CancellationToken.None));
        Assert.Equal(ErrorCodes.IdempotencyKeyReused, mismatchEx.ErrorCode);
    }

    [Fact]
    public async Task LeaseLifecycle_ActiveConflict_ExpiredSameReclaim_ExpiredDifferentThrows422()
    {
        var tenantId = TenantId.New();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        var tenantContext = new AsyncLocalTenantContext();
        var store = new PostgresIdempotencyStore(fixture.AppDataSource, tenantContext, fakeTime);
        var scope = new IdempotencyScope(PlatformJsonOptions.Default);
        var behavior = new IdempotencyBehavior<TestCommand, TestResultDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);

        // Simulate crashed pod leaving an active in_progress row
        var initial = await store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, FingerprintA, CancellationToken.None);
        Assert.True(initial.Acquired);

        // 4. Active lease -> 409 IDEMPOTENCY_IN_PROGRESS
        var conflictEx = await Assert.ThrowsAsync<ConflictException>(() =>
            behavior.Handle(
                new TestCommand(Key, FingerprintA),
                () => Task.FromResult(new TestResultDto("never")),
                CancellationToken.None));
        Assert.Equal(ErrorCodes.IdempotencyInProgress, conflictEx.ErrorCode);

        // Advance past 60s lease expiry
        fakeTime.Advance(TimeSpan.FromSeconds(61));

        // 5. Expired lease + DIFFERENT fingerprint -> MUST NOT overwrite fingerprint; MUST throw 422
        var reusedEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            behavior.Handle(
                new TestCommand(Key, FingerprintB),
                () => Task.FromResult(new TestResultDto("never")),
                CancellationToken.None));
        Assert.Equal(ErrorCodes.IdempotencyKeyReused, reusedEx.ErrorCode);

        // 6. Expired lease + SAME fingerprint -> reclaims lease cleanly
        var reclaimed = await store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, FingerprintA, CancellationToken.None);
        Assert.True(reclaimed.Acquired);
        Assert.Equal(initial.RecordId, reclaimed.RecordId);
    }

    [Fact]
    public async Task PreCommitException_ReleasesInProgressRowEvenWhenCallerTokenIsCanceled()
    {
        var tenantId = TenantId.New();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        var tenantContext = new AsyncLocalTenantContext();
        var store = new PostgresIdempotencyStore(fixture.AppDataSource, tenantContext, fakeTime);
        var scope = new IdempotencyScope(PlatformJsonOptions.Default);
        var behavior = new IdempotencyBehavior<TestCommand, TestResultDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            behavior.Handle(
                new TestCommand(Key, FingerprintA),
                async () =>
                {
                    await cts.CancelAsync();
                    throw new OperationCanceledException(cts.Token);
                },
                cts.Token));

        // Immediately after failure, a fresh request acquires the key (row was released)
        var nextLease = await store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, FingerprintA, CancellationToken.None);
        Assert.True(nextLease.Acquired);
    }

    private sealed record TestCommand(string IdempotencyKey, string PayloadFingerprint) : IIdempotentCommand;

    private sealed record TestResultDto(string DocumentId);
}
