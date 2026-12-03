using System.Net;
using Microsoft.Extensions.Options;
using NSubstitute;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Integration;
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
    [InlineData("SELECT * FROM users UNION SELECT * FROM pg_shadow; UPDATE users SET is_active = false")]
    [InlineData("   ")]
    public void SqlReadOnlyAstGuard_Should_Reject_Mutations_And_MultiStatement_Sql(string sql)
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
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }));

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
            Options.Create(new EgressPolicyOptions { AllowPrivateNetworkInDev = false }));

        var endpoint = await validator.ResolveAndPinAsync(Guid.CreateVersion7(), "db.example.com", 5432, CancellationToken.None);

        Assert.Equal("db.example.com", endpoint.OriginalHost);
        Assert.Equal(publicIp, endpoint.PinnedIp);
        Assert.Equal(5432, endpoint.Port);
        await cidrReader.DidNotReceive().GetAllowedCidrsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void DataConnection_And_Dataset_Should_Enforce_Optimistic_Concurrency_Version()
    {
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var tenantId = TenantId.New();

        var conn = DataConnection.Create(tenantId, "ERP DB", DatabaseProvider.PostgreSql, "v1:cipher", now);
        Assert.Throws<ConcurrencyVersionMismatchException>(() =>
            conn.Update(
                new DataConnectionUpdateInput
                {
                    Name = "ERP DB 2",
                    Provider = DatabaseProvider.PostgreSql,
                    ExpectedVersion = 99,
                },
                now.AddMinutes(1)));

        var dataset = Dataset.Create(
            new DatasetCreationInput
            {
                TenantId = tenantId,
                DataConnectionId = conn.Id,
                Alias = DatasetAlias.Create("sales_summary"),
                Name = "Sales Summary",
                SqlQueryTemplate = "SELECT 1",
                ParameterSchemaJson = "{}",
                CacheTtlSeconds = 60,
            },
            now);

        Assert.Throws<ConcurrencyVersionMismatchException>(() =>
            dataset.Update(
                new DatasetUpdateInput
                {
                    DataConnectionId = conn.Id,
                    Name = "Updated",
                    SqlQueryTemplate = "SELECT 2",
                    ParameterSchemaJson = "{}",
                    CacheTtlSeconds = 30,
                    ExpectedVersion = 99,
                },
                now.AddMinutes(1)));
    }
}
