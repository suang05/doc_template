using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Application.Features.Tenancy.UpdateTenantQuota;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Domain.Tenancy.Events;
using Xunit;

namespace SmkDoc.Tests.Unit.Tenancy;

public sealed class TenantAggregateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_Should_Initialize_Active_Tenant_And_Emit_Created_Event()
    {
        var tenant = Tenant.Create(TenantSlug.Create("  Acme-Corp "), "Acme Corporation", TenantQuota.Default(), Now);

        Assert.Equal("acme-corp", tenant.Slug.Value);
        Assert.Equal("Acme Corporation", tenant.Name);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Equal(1L, tenant.Version);
        var ev = Assert.IsType<TenantCreatedDomainEvent>(Assert.Single(tenant.DomainEvents));
        Assert.Equal(tenant.Id, ev.TenantId);
        Assert.Equal("acme-corp", ev.Slug);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-leading-dash")]
    [InlineData("trailing-dash-")]
    [InlineData("double--dash")]
    [InlineData("bad_underscore")]
    [InlineData("has space")]
    public void TenantSlug_Create_Should_Reject_Invalid_Format(string raw)
    {
        Assert.Throws<DomainValidationException>(() => TenantSlug.Create(raw));
    }

    [Fact]
    public void Suspend_And_Activate_Should_Enforce_Lifecycle_Transitions_And_Emit_Events()
    {
        var tenant = Tenant.Create(TenantSlug.Create("alpha"), "Alpha", TenantQuota.Default(), Now);
        tenant.ClearDomainEvents();

        tenant.Suspend(Now.AddMinutes(5));
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Equal(2L, tenant.Version);
        Assert.IsType<TenantSuspendedDomainEvent>(Assert.Single(tenant.DomainEvents));

        var ex = Assert.Throws<BusinessRuleViolationException>(() => tenant.Suspend(Now.AddMinutes(6)));
        Assert.Equal(ErrorCodes.ResourceConflict, ex.ErrorCode);

        tenant.ClearDomainEvents();
        tenant.Activate(Now.AddMinutes(10));
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Equal(3L, tenant.Version);
        Assert.IsType<TenantActivatedDomainEvent>(Assert.Single(tenant.DomainEvents));

        Assert.Throws<BusinessRuleViolationException>(() => tenant.Activate(Now.AddMinutes(11)));
    }

    [Fact]
    public void UpdateQuota_Should_Validate_Bounds_And_Increment_Version()
    {
        var tenant = Tenant.Create(TenantSlug.Create("beta"), "Beta", TenantQuota.Default(), Now);

        Assert.Throws<DomainValidationException>(() => TenantQuota.Create(new TenantQuota { MaxTemplatesPerTenant = 0 }));
        Assert.Throws<DomainValidationException>(() => TenantQuota.Create(new TenantQuota { RetentionDays = 0 }));

        var updated = TenantQuota.Create(new TenantQuota
        {
            MaxTemplatesPerTenant = 250,
            MaxDocumentsPerMonth = 100_000,
            MaxBatchItems = 500,
            MaxStorageMb = 20_480,
            RetentionDays = 180,
        });
        tenant.UpdateQuota(updated, Now.AddHours(1));

        Assert.Equal(250, tenant.Quota.MaxTemplatesPerTenant);
        Assert.Equal(180, tenant.Quota.RetentionDays);
        Assert.Equal(2L, tenant.Version);
    }

    [Fact]
    public void WebhookConfig_Create_Should_Require_Https_By_Default_And_Allow_Http_Only_When_Opted_In()
    {
        var valid = WebhookConfig.Create(new Uri("https://hooks.acme.example/doc-events"), "v1:nonce:cipher:tag", true);
        Assert.Equal("https://hooks.acme.example/doc-events", valid.CallbackUrl);
        Assert.True(valid.IsEnabled);

        Assert.Throws<DomainValidationException>(() =>
            WebhookConfig.Create(new Uri("http://hooks.acme.example/doc-events"), "v1:nonce:cipher:tag", true));

        var devHttp = WebhookConfig.Create(
            new Uri("http://localhost:9999/webhook"),
            "v1:nonce:cipher:tag",
            true,
            allowInsecureHttp: true);
        Assert.Equal("http://localhost:9999/webhook", devHttp.CallbackUrl);

        Assert.Throws<DomainValidationException>(() =>
            WebhookConfig.Create(new Uri("ftp://hooks.acme.example/file"), "v1:nonce:cipher:tag", true));
        Assert.Throws<DomainValidationException>(() =>
            WebhookConfig.Create(new Uri("/relative/path", UriKind.Relative), "v1:nonce:cipher:tag", true));
    }

    [Theory]
    [InlineData("10.20.0.0/16", true)]
    [InlineData("203.0.113.10/32", true)]
    [InlineData("0.0.0.0/0", false)]
    [InlineData("::/0", false)]
    [InlineData("127.0.0.1/32", false)]
    [InlineData("169.254.169.254/32", false)]
    [InlineData("fe80::/10", false)]
    [InlineData("not-a-cidr", false)]
    [InlineData("10.20.0.1", false)]
    public void EgressCidrRules_Should_Enforce_Valid_NonWildcard_NonLoopback_NonImds_Cidrs(string cidr, bool expectedValid)
    {
        Assert.Equal(expectedValid, EgressCidrRules.IsValidCidr(cidr));
    }

    [Fact]
    public async Task UpdateTenantQuotaCommandValidator_Should_Collect_All_Invalid_Quota_Fields()
    {
        var validator = new UpdateTenantQuotaCommandValidator();
        var command = new UpdateTenantQuotaCommand(
            Guid.CreateVersion7(),
            new TenantQuotaDto
            {
                MaxTemplatesPerTenant = 0,
                MaxDocumentsPerMonth = -1,
                MaxBatchItems = 501,
                MaxStorageMb = 10,
                RetentionDays = 0,
            });

        var result = await validator.ValidateAsync(command);
        Assert.False(result.IsValid);
        Assert.Equal(5, result.Errors.Count);
    }
}
