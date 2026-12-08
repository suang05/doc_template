using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Api.Controllers.Authoring;
using SmkDoc.Api.Controllers.Integration;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Integration.UpdateDataset;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.ExternalData;
using SmkDoc.Infrastructure.Security;
using Xunit;

namespace SmkDoc.Tests.Unit.Integration;

public sealed class SsrfAndSqlGuardTests
{
    private readonly SqlReadOnlyAstGuard _sqlGuard = new();

    [Theory]
    [InlineData("SELECT id, name FROM orders WHERE tenant_id = @tid")]
    [InlineData("WITH totals AS (SELECT customer_id, SUM(amount) AS total FROM invoices GROUP BY customer_id) SELECT * FROM totals;")]
    [InlineData("-- harmless comment with DROP TABLE\nSELECT 'DELETE FROM users' AS label, id FROM customers")]
    public void SqlReadOnlyAstGuard_Should_Allow_Single_ReadOnly_Select_Or_Cte(string sql)
    {
        var ex = Record.Exception(() => _sqlGuard.EnsureReadOnlySelect(sql));
        Assert.Null(ex);
    }

    [Theory]
    [InlineData("DELETE FROM orders WHERE id = 1")]
    [InlineData("INSERT INTO logs VALUES (1)")]
    [InlineData("UPDATE orders SET total = 0")]
    [InlineData("SELECT * FROM orders; DROP TABLE orders")]
    [InlineData("SELECT * INTO hacked_table FROM orders")]
    [InlineData("EXEC xp_cmdshell 'whoami'")]
    [InlineData("SELECT * FROM users /*!50000 ; DROP TABLE users */")]
    [InlineData("SELECT $$DROP TABLE users$$ FROM orders")]
    [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'Server=x;', 'SELECT 1')")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("SELECT pg_sleep(10)")]
    [InlineData("SELECT LOAD_FILE('/etc/passwd')")]
    [InlineData("SELECT BENCHMARK(1000000, MD5('x'))")]
    [InlineData("SELECT 1 WAITFOR DELAY '0:0:5'")]
    [InlineData("SELECT 1; DBCC CHECKDB")]
    [InlineData("   ")]
    public void SqlReadOnlyAstGuard_Should_Reject_Mutations_Executable_Comments_And_Dollar_Quoting(string sql)
    {
        var ex = Assert.Throws<DomainValidationException>(() => _sqlGuard.EnsureReadOnlySelect(sql));
        Assert.Equal(ErrorCodes.InvalidSqlQuery, ex.ErrorCode);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("169.254.169.254")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("100.64.0.10")]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.20")]
    public async Task ConnectionHostValidator_Should_Block_Loopback_LinkLocal_Imds_And_Private_Ips_By_Default(string ipText)
    {
        var dns = Substitute.For<IDnsAddressResolver>();
        dns.ResolveAsync("evil.example", Arg.Any<CancellationToken>())
            .Returns([IPAddress.Parse(ipText)]);

        var cidrReader = Substitute.For<ITenantEgressCidrReader>();
        cidrReader.GetAllowedCidrsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<IPNetwork>)[]);

        var validator = new ConnectionHostValidator(
            cidrReader,
            dns,
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }),
            NullLogger<ConnectionHostValidator>.Instance);

        var ex = await Assert.ThrowsAsync<SecurityViolationException>(() =>
            validator.ResolveAndPinAsync(Guid.CreateVersion7(), "evil.example", 5432, CancellationToken.None));

        Assert.Equal(ErrorCodes.EgressDenied, ex.ErrorCode);
    }

    [Fact]
    public async Task ConnectionHostValidator_Should_Pin_Public_Ip_Address_Without_Querying_Tenant_Cidrs()
    {
        var publicIp = new IPAddress([93, 184, 216, 34]);
        var dns = Substitute.For<IDnsAddressResolver>();
        dns.ResolveAsync("db.example.com", Arg.Any<CancellationToken>())
            .Returns([publicIp]);

        var cidrReader = Substitute.For<ITenantEgressCidrReader>();
        var validator = new ConnectionHostValidator(
            cidrReader,
            dns,
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }),
            NullLogger<ConnectionHostValidator>.Instance);

        var endpoint = await validator.ResolveAndPinAsync(Guid.CreateVersion7(), "db.example.com", 5432, CancellationToken.None);

        Assert.Equal("db.example.com", endpoint.OriginalHost);
        Assert.Equal(publicIp, endpoint.PinnedIp);
        Assert.Equal(5432, endpoint.Port);
        await cidrReader.DidNotReceive().GetAllowedCidrsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void DataConnectionTester_ValidateAndEncrypt_Should_Reject_Malformed_Connection_String_Before_Encrypting()
    {
        var registry = new SqlDriverStrategyRegistry([new PostgreSqlDriverStrategy(_sqlGuard)]);
        var encryptor = Substitute.For<ISecretEncryptor>();
        var tester = new DataConnectionTester(registry, Substitute.For<IConnectionHostValidator>(), encryptor);

        Assert.Throws<DomainValidationException>(() =>
            tester.ValidateAndEncrypt(DatabaseProvider.PostgreSql, "not_a_valid_key_value_connection_string"));

        Assert.Throws<DomainValidationException>(() =>
            tester.ValidateAndEncrypt(DatabaseProvider.PostgreSql, "Database=erp;Username=ro"));

        encryptor.DidNotReceive().Encrypt(Arg.Any<string>());
    }

    [Fact]
    public async Task UpdateDataset_Should_FailFast_With_PreconditionFailed_Before_Checking_Connection_Or_Sql()
    {
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var dataset = Dataset.Create(
            new DatasetCreationInput
            {
                TenantId = TenantId.New(),
                DataConnectionId = DataConnectionId.New(),
                Alias = DatasetAlias.Create("sales_summary"),
                Name = "Sales",
                SqlQueryTemplate = "SELECT 1",
                ParameterSchemaJson = "{}",
                CacheTtlSeconds = 60,
            },
            now);

        var repo = Substitute.For<IDatasetRepository>();
        repo.FindByIdAsync(dataset.Id, Arg.Any<CancellationToken>()).Returns(dataset);
        var sqlGuard = Substitute.For<ISqlQueryGuard>();

        var handler = new UpdateDatasetCommandHandler(
            repo,
            sqlGuard,
            Substitute.For<IDatasetCacheInvalidator>(),
            Substitute.For<IUnitOfWork>(),
            new FakeTimeProvider(now));

        await Assert.ThrowsAsync<ConcurrencyVersionMismatchException>(() => handler.Handle(
            new UpdateDatasetCommand
            {
                DatasetId = dataset.Id.Value,
                DataConnectionId = dataset.DataConnectionId.Value,
                Name = "Stale",
                SqlQueryTemplate = "SELECT 2",
                CacheTtlSeconds = 30,
                ExpectedVersion = 99,
            },
            CancellationToken.None));

        await repo.DidNotReceive().ConnectionExistsAsync(Arg.Any<DataConnectionId>(), Arg.Any<CancellationToken>());
        sqlGuard.DidNotReceive().EnsureReadOnlySelect(Arg.Any<string>());
    }

    [Fact]
    public void DataConnection_Update_Should_Require_New_ConnectionString_When_Changing_Provider()
    {
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var conn = DataConnection.Create(TenantId.New(), "ERP PG", DatabaseProvider.PostgreSql, "v1:pg-cipher", now);

        Assert.Throws<DomainValidationException>(() =>
            conn.Update(
                new DataConnectionUpdateInput
                {
                    Name = "ERP SQL Server",
                    Provider = DatabaseProvider.SqlServer,
                    EncryptedConnectionString = null,
                    ExpectedVersion = 1,
                },
                now.AddMinutes(1)));

        conn.Update(
            new DataConnectionUpdateInput
            {
                Name = "ERP SQL Server",
                Provider = DatabaseProvider.SqlServer,
                EncryptedConnectionString = "v1:mssql-cipher",
                ExpectedVersion = 1,
            },
            now.AddMinutes(1));

        Assert.Equal(DatabaseProvider.SqlServer, conn.Provider);
        Assert.Equal("v1:mssql-cipher", conn.EncryptedConnectionString);
    }

    [Fact]
    public void MySqlDriverStrategy_ValidatePinnedTlsCertificate_Should_Enforce_Chain_And_OriginalHost_Match()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=db.customer.example", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("db.customer.example");
        req.CertificateExtensions.Add(san.Build());
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        Assert.True(MySqlDriverStrategy.ValidatePinnedTlsCertificate(
            cert, SslPolicyErrors.RemoteCertificateNameMismatch, "db.customer.example", verifyHostname: true));
        Assert.False(MySqlDriverStrategy.ValidatePinnedTlsCertificate(
            cert, SslPolicyErrors.RemoteCertificateNameMismatch, "attacker.example", verifyHostname: true));
        Assert.False(MySqlDriverStrategy.ValidatePinnedTlsCertificate(
            cert, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch, "db.customer.example", verifyHostname: true));
        Assert.True(MySqlDriverStrategy.ValidatePinnedTlsCertificate(
            cert, SslPolicyErrors.RemoteCertificateNameMismatch, "other.example", verifyHostname: false));
        Assert.False(MySqlDriverStrategy.ValidatePinnedTlsCertificate(
            cert, SslPolicyErrors.RemoteCertificateChainErrors, "db.customer.example", verifyHostname: false));
    }

    [Fact]
    public void SqlServerDriverStrategy_BuildPinnedConnectionString_Should_Pin_Ip_And_Disable_IntegratedSecurity()
    {
        var endpoint = new ValidatedEndpoint("sql.customer.example", new IPAddress([93, 184, 216, 34]), 1433);
        var pinned = SqlServerDriverStrategy.BuildPinnedConnectionString(
            "Server=sql.customer.example;Database=erp;Integrated Security=true;Pooling=true;",
            endpoint);

        var csb = new SqlConnectionStringBuilder(pinned);
        Assert.Equal("tcp:93.184.216.34,1433", csb.DataSource);
        Assert.Equal("sql.customer.example", csb.HostNameInCertificate);
        Assert.False(csb.IntegratedSecurity);
        Assert.False(csb.Pooling);
        Assert.Equal(ApplicationIntent.ReadOnly, csb.ApplicationIntent);
    }

    [Fact]
    public void DatasetsController_And_FontsController_Should_Enforce_LeastPrivilege_Authorization_Policies()
    {
        var datasetsAuth = typeof(DatasetsController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .OfType<AuthorizeAttribute>()
            .Single();
        Assert.Equal(AuthorizationPolicies.CanManageDatasets, datasetsAuth.Policy);
        Assert.All(
            typeof(DatasetsController).GetMethods().Where(m => m.DeclaringType == typeof(DatasetsController)),
            method => Assert.Empty(method.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)));

        var fontsAuth = typeof(FontsController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .OfType<AuthorizeAttribute>()
            .Single();
        Assert.Equal(AuthorizationPolicies.CanManageTemplates, fontsAuth.Policy);
        Assert.All(
            typeof(FontsController).GetMethods().Where(m => m.DeclaringType == typeof(FontsController)),
            method => Assert.Empty(method.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)));
    }

    [Fact]
    public void AddInfrastructureKernel_Should_FailFast_When_MinioOptions_Missing_In_Runtime_Mode()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=127.0.0.1;Port=5432;Database=smk;Username=smk_app;Password=pw",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOptions<MinioOptions>();
        services.AddInfrastructureKernel(config, allowMissingConnectionString: false);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<Minio.IMinioClient>());
    }
}
