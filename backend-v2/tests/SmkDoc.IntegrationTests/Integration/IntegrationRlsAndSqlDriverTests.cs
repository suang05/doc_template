using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Integration.DeleteDataConnection;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.ExternalData;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Integration;

[Collection("PostgresIntegration")]
public sealed class IntegrationRlsAndSqlDriverTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task DataConnections_And_Datasets_Should_Be_Rls_Isolated_Encrypted_And_Block_Delete_When_Referenced()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        var encOpts = new EncryptionOptions { ActiveKeyId = "v1" };
        encOpts.KeyRing["v1"] = Convert.ToBase64String(new byte[32] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32 });
        var encryptor = new AesGcmSecretEncryptor(Options.Create(encOpts));

        Tenant tenantA;
        Tenant tenantB;
        using (tenantContext.BeginControlPlaneScope("user:super@smk.local", ActorType.SuperAdmin, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            tenantA = Tenant.Create(TenantSlug.Create("integ-a"), "Integ A", TenantQuota.Default(), now);
            tenantB = Tenant.Create(TenantSlug.Create("integ-b"), "Integ B", TenantQuota.Default(), now);
            db.Tenants.AddRange(tenantA, tenantB);
            await db.SaveChangesAsync();
        }

        Guid connAId;
        Guid datasetAId;
        const string plainSecret = "Host=erp.internal;Port=5432;Database=erp;Username=ro;Password=SuperSecretPassword123!";

        using (tenantContext.BeginTenantScope(tenantA.Id, "user:admin@integ-a.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var connRepo = new DataConnectionRepository(db);
            var dsRepo = new DatasetRepository(db);
            var uow = new UnitOfWork(db);

            var cipher = encryptor.Encrypt(plainSecret);
            Assert.StartsWith("v1:", cipher, StringComparison.Ordinal);
            Assert.DoesNotContain("SuperSecretPassword123!", cipher, StringComparison.Ordinal);

            var conn = DataConnection.Create(tenantA.Id, "ERP Read Replica", DatabaseProvider.PostgreSql, cipher, now);
            var ds = Dataset.Create(
                new DatasetCreationInput
                {
                    TenantId = tenantA.Id,
                    DataConnectionId = conn.Id,
                    Alias = DatasetAlias.Create("erp_invoices"),
                    Name = "ERP Invoices",
                    SqlQueryTemplate = "SELECT 1 AS num",
                    ParameterSchemaJson = "{}",
                    CacheTtlSeconds = 60,
                },
                now);

            connRepo.Add(conn);
            dsRepo.Add(ds);
            await uow.CommitAsync(CancellationToken.None);
            connAId = conn.Id.Value;
            datasetAId = ds.Id.Value;

            // Deleting DataConnection referenced by Dataset must fail with 409 Conflict
            var deleteHandler = new DeleteDataConnectionCommandHandler(connRepo, uow);
            var conflict = await Assert.ThrowsAsync<ConflictException>(() =>
                deleteHandler.Handle(new DeleteDataConnectionCommand(connAId), CancellationToken.None));
            Assert.Equal(ErrorCodes.ResourceConflict, conflict.ErrorCode);
        }

        // Tenant B cannot see Tenant A's DataConnection or Dataset
        using (tenantContext.BeginTenantScope(tenantB.Id, "user:admin@integ-b.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var readModel = new IntegrationReadModel(db);

            Assert.Null(await readModel.GetConnectionByIdAsync(connAId, CancellationToken.None));
            Assert.Null(await readModel.GetDatasetByIdAsync(datasetAId, CancellationToken.None));
            Assert.Empty((await readModel.ListConnectionsAsync(1, 20, null, CancellationToken.None)).Items);
            Assert.Empty((await readModel.ListDatasetsAsync(1, 20, null, CancellationToken.None)).Items);
        }
    }

    [Fact]
    public async Task PostgreSqlDriverStrategy_Should_Verify_ReadOnly_Execute_Query_And_Enforce_MaxRows_Cap()
    {
        var sqlGuard = new SqlReadOnlyAstGuard();
        var strategy = new PostgreSqlDriverStrategy(sqlGuard);
        var (host, port) = strategy.ExtractHostAndPort(fixture.AppConnectionString);
        var pinnedIp = IPAddress.TryParse(host, out var parsed) ? parsed : IPAddress.Loopback;
        var endpoint = new ValidatedEndpoint(host, pinnedIp, port);

        // 1. Live connectivity + read-only verification
        var probe = await strategy.TestConnectivityAsync(fixture.AppConnectionString, endpoint, CancellationToken.None);
        Assert.True(probe.Reachable);
        Assert.True(probe.ReadOnlyVerified);
        Assert.False(string.IsNullOrWhiteSpace(probe.ServerVersion));

        // 2. Parameterized SELECT execution
        var result = await strategy.ExecuteReadOnlyAsync(
            new SqlQueryExecutionInput
            {
                PlainConnectionString = fixture.AppConnectionString,
                Endpoint = endpoint,
                Sql = "SELECT generate_series(1, @limit) AS n",
                Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["limit"] = 3 },
                MaxRows = 10,
            },
            CancellationToken.None);

        Assert.Equal(3, result.Rows.Count);
        Assert.Equal(1, result.Rows[0]["n"]);
        Assert.Equal(3, result.Rows[2]["n"]);

        // 3. Row limit overflow -> 422 DATASET_ROW_LIMIT_EXCEEDED
        var capEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            strategy.ExecuteReadOnlyAsync(
                new SqlQueryExecutionInput
                {
                    PlainConnectionString = fixture.AppConnectionString,
                    Endpoint = endpoint,
                    Sql = "SELECT generate_series(1, 10) AS n",
                    Parameters = new Dictionary<string, object?>(StringComparer.Ordinal),
                    MaxRows = 5,
                },
                CancellationToken.None));

        Assert.Equal(ErrorCodes.DatasetRowLimitExceeded, capEx.ErrorCode);
    }

    [Fact]
    public async Task ConnectionHostValidator_Should_Respect_Tenant_AllowedEgressCidrs_And_Block_Others()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        Tenant tenant;

        using (tenantContext.BeginControlPlaneScope("user:super@smk.local", ActorType.SuperAdmin, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            tenant = Tenant.Create(TenantSlug.Create("egress-cidr"), "Egress CIDR Tenant", TenantQuota.Default(), now);
            tenant.UpdateDetails("Egress CIDR Tenant", null, ["10.50.0.0/16"], now.AddSeconds(1));
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
        }

        var dns = Substitute.For<IDnsAddressResolver>();
        var allowedIp = new IPAddress([10, 50, 1, 25]);
        var blockedIp = new IPAddress([10, 99, 1, 25]);
        dns.ResolveAsync("erp.internal", Arg.Any<CancellationToken>()).Returns([allowedIp]);
        dns.ResolveAsync("other.internal", Arg.Any<CancellationToken>()).Returns([blockedIp]);

        var validator = new ConnectionHostValidator(
            new PostgresTenantEgressCidrReader(fixture.AppDataSource),
            dns,
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }),
            NullLogger<ConnectionHostValidator>.Instance);

        var pinned = await validator.ResolveAndPinAsync(tenant.Id.Value, "erp.internal", 5432, CancellationToken.None);
        Assert.Equal(allowedIp, pinned.PinnedIp);

        var denied = await Assert.ThrowsAsync<SecurityViolationException>(() =>
            validator.ResolveAndPinAsync(tenant.Id.Value, "other.internal", 5432, CancellationToken.None));
        Assert.Equal(ErrorCodes.EgressDenied, denied.ErrorCode);
    }

    [Fact]
    public async Task DatasetExecutionAdapter_Should_Reject_Inactive_DataConnection_Before_Decrypting_Or_Connecting()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        Tenant tenant;

        using (tenantContext.BeginControlPlaneScope("user:super@smk.local", ActorType.SuperAdmin, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            tenant = Tenant.Create(TenantSlug.Create("inactive-conn"), "Inactive Conn Tenant", TenantQuota.Default(), now);
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
        }

        Guid datasetId;
        using (tenantContext.BeginTenantScope(tenant.Id, "user:admin@inactive-conn.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var connRepo = new DataConnectionRepository(db);
            var dsRepo = new DatasetRepository(db);
            var uow = new UnitOfWork(db);

            var conn = DataConnection.Create(tenant.Id, "Suspended ERP", DatabaseProvider.PostgreSql, "v1:cipher", now);
            conn.Update(
                new DataConnectionUpdateInput
                {
                    Name = "Suspended ERP",
                    Provider = DatabaseProvider.PostgreSql,
                    IsActive = false,
                    ExpectedVersion = 1,
                },
                now.AddSeconds(1));

            var ds = Dataset.Create(
                new DatasetCreationInput
                {
                    TenantId = tenant.Id,
                    DataConnectionId = conn.Id,
                    Alias = DatasetAlias.Create("suspended_ds"),
                    Name = "Suspended Dataset",
                    SqlQueryTemplate = "SELECT 1",
                    ParameterSchemaJson = "{}",
                    CacheTtlSeconds = 0,
                },
                now.AddSeconds(2));

            connRepo.Add(conn);
            dsRepo.Add(ds);
            await uow.CommitAsync(CancellationToken.None);
            datasetId = ds.Id.Value;

            var encryptor = Substitute.For<ISecretEncryptor>();
            var hostValidator = Substitute.For<IConnectionHostValidator>();
            var adapter = new DatasetExecutionAdapter(
                db,
                encryptor,
                hostValidator,
                new SqlDriverStrategyRegistry([new PostgreSqlDriverStrategy(new SqlReadOnlyAstGuard())]),
                Options.Create(new EgressPolicyOptions()));

            var ex = await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
                adapter.ExecuteAsync(
                    new DatasetExecutionRequest
                    {
                        TenantId = tenant.Id.Value,
                        DatasetId = datasetId,
                        Parameters = new Dictionary<string, object?>(StringComparer.Ordinal),
                    },
                    CancellationToken.None));

            Assert.Equal(ErrorCodes.ResourceConflict, ex.ErrorCode);
            encryptor.DidNotReceive().Decrypt(Arg.Any<string>());
            await hostValidator.DidNotReceive().ResolveAndPinAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>());
        }
    }
}
