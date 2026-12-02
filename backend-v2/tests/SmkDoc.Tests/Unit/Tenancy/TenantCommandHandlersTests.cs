using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.CreateTenant;
using SmkDoc.Application.Features.Tenancy.UpdateTenant;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;
using Xunit;

namespace SmkDoc.Tests.Unit.Tenancy;

public sealed class TenantCommandHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateTenantCommandHandler_Should_Reject_Duplicate_Slug_With_Conflict()
    {
        var repo = Substitute.For<ITenantRepository>();
        repo.ExistsBySlugAsync(Arg.Any<TenantSlug>(), Arg.Any<CancellationToken>()).Returns(true);
        var uow = Substitute.For<IUnitOfWork>();
        var handler = new CreateTenantCommandHandler(repo, uow, new FakeTimeProvider(Now));

        var ex = await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new CreateTenantCommand { Slug = "acme", Name = "Acme" }, CancellationToken.None));

        Assert.Equal(ErrorCodes.DuplicateSlug, ex.ErrorCode);
        await uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateTenantCommandHandler_Should_Preserve_Webhook_When_Omitted_And_Clear_Only_When_Explicit()
    {
        var tenant = Tenant.Create(TenantSlug.Create("acme"), "Acme", TenantQuota.Default(), Now);
        tenant.UpdateDetails(
            "Acme",
            WebhookConfig.Create(new Uri("https://hooks.acme.example/events"), "v1:enc:secret:tag", isEnabled: true),
            ["10.20.0.0/16"],
            Now);

        var repo = Substitute.For<ITenantRepository>();
        repo.FindByIdAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(tenant);
        var encryptor = Substitute.For<ISecretEncryptor>();
        var policy = Substitute.For<IEgressRuntimePolicy>();
        policy.AllowInsecureHttpWebhooks.Returns(false);
        var uow = Substitute.For<IUnitOfWork>();
        var handler = new UpdateTenantCommandHandler(repo, encryptor, policy, uow, new FakeTimeProvider(Now.AddMinutes(5)));

        // 1. Update name only -> MUST preserve existing webhook and encrypted secret
        var preserved = await handler.Handle(
            new UpdateTenantCommand { TenantId = tenant.Id.Value, Name = "Acme Renamed" },
            CancellationToken.None);

        Assert.Equal("Acme Renamed", preserved.Name);
        Assert.NotNull(preserved.WebhookConfig);
        Assert.Equal("https://hooks.acme.example/events", preserved.WebhookConfig.CallbackUrl);
        Assert.True(preserved.WebhookConfig.HasSecretConfigured);
        Assert.True(preserved.WebhookConfig.IsEnabled);

        // 2. Reject plaintext http:// when AllowInsecureHttpWebhooks is false (Production)
        await Assert.ThrowsAsync<DomainValidationException>(() =>
            handler.Handle(
                new UpdateTenantCommand
                {
                    TenantId = tenant.Id.Value,
                    Name = "Acme Renamed",
                    WebhookCallbackUrl = "http://insecure.acme.example/hook",
                },
                CancellationToken.None));

        // 3. Explicit ClearWebhook = true -> removes webhook cleanly
        var cleared = await handler.Handle(
            new UpdateTenantCommand
            {
                TenantId = tenant.Id.Value,
                Name = "Acme Cleared",
                ClearWebhook = true,
            },
            CancellationToken.None);

        Assert.Null(cleared.WebhookConfig);
    }

    [Fact]
    public async Task UpdateTenantCommandValidator_Should_Reject_Invalid_Cidrs_And_Bad_Webhook_Url()
    {
        var validator = new UpdateTenantCommandValidator();
        var command = new UpdateTenantCommand
        {
            TenantId = Guid.CreateVersion7(),
            Name = "Acme",
            WebhookCallbackUrl = "ftp://invalid.example/hook",
            WebhookHmacSecret = "short",
            AllowedEgressCidrs = ["0.0.0.0/0", "169.254.169.254/32", "not-a-cidr"],
        };

        var result = await validator.ValidateAsync(command);
        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count >= 5);
    }
}
