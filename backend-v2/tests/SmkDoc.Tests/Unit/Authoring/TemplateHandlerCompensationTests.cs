using System.Text;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.CreateTemplate;
using SmkDoc.Application.Features.Authoring.DeleteTemplate;
using SmkDoc.Application.Features.Authoring.UploadFont;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Tests.Common.Builders;
using Xunit;

namespace SmkDoc.Tests.Unit.Authoring;

public sealed class TemplateHandlerCompensationTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateTemplate_Should_Run_Compensating_Storage_Delete_When_UnitOfWork_Commit_Fails()
    {
        var tenantId = TenantId.New();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.GetRequiredTenantId().Returns(tenantId);

        var repo = Substitute.For<ITemplateRepository>();
        repo.ExistsBySlugAsync(Arg.Any<TemplateSlug>(), Arg.Any<CancellationToken>()).Returns(false);
        repo.CountActiveAsync(Arg.Any<CancellationToken>()).Returns(0);

        var policy = Substitute.For<ITemplateAuthoringPolicy>();
        policy.ParseAndVerifyBindingsAsync(Arg.Any<IReadOnlyList<DatasetBindingDto>?>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<DatasetBinding>?)null);

        const string uploadedKey = "tenants/t/templates/tpl/v1.html";
        var ingestor = Substitute.For<ITemplateAssetIngestor>();
        ingestor.ScanHashAndUploadAsync(Arg.Any<TemplateAssetUploadInput>(), Arg.Any<CancellationToken>())
            .Returns(new StoredTemplateAsset
            {
                Format = TemplateFormat.Html,
                FileExtension = "html",
                ContentType = "text/html; charset=utf-8",
                StorageKey = uploadedKey,
                FileSizeBytes = 25,
                Sha256Hex = new string('c', 64),
                DiscoveredVariables = ["customer.name"],
                SuggestedVariableSchemaJson = """{"type":"object"}""",
                UploadedAt = FixedTime,
            });

        var uow = Substitute.For<IUnitOfWork>();
        uow.CommitAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Simulated DB crash"));

        var handler = new CreateTemplateCommandHandler(tenantContext, repo, policy, ingestor, uow);
        await using var inputStream = new MemoryStream(Encoding.UTF8.GetBytes("<p>{{ customer.name }}</p>"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new CreateTemplateCommand
            {
                Slug = "compensation-test",
                Name = "Compensation Test",
                FileName = "test.html",
                FileContent = inputStream,
            },
            CancellationToken.None));

        await ingestor.Received(1).TryDeleteOrphanAsync(uploadedKey, CancellationToken.None);
    }

    [Fact]
    public async Task DeleteTemplate_Should_Delete_All_Version_Storage_Objects_After_Commit()
    {
        var entity = new TemplateBuilder().At(FixedTime).Build();
        entity.AddDraftVersion(
            new TemplateVersionCreationInput
            {
                Format = TemplateFormat.Html,
                StorageKey = "tenants/t1/templates/tpl1/v2.html",
                Sha256 = Sha256Hash.Create(new string('b', 64)),
                VariableSchemaJson = "{}",
            },
            FixedTime.AddMinutes(1));

        var repo = Substitute.For<ITemplateRepository>();
        repo.FindByIdWithVersionsAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        var ingestor = Substitute.For<ITemplateAssetIngestor>();
        var cacheInvalidator = Substitute.For<IAuthoringCacheInvalidator>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new DeleteTemplateCommandHandler(repo, ingestor, cacheInvalidator, uow);
        await handler.Handle(new DeleteTemplateCommand(entity.Id.Value), CancellationToken.None);

        repo.Received(1).Remove(entity);
        await uow.Received(1).CommitAsync(CancellationToken.None);
        await cacheInvalidator.Received(1).InvalidateTemplateAsync(entity.TenantId.Value, entity.Slug.Value, CancellationToken.None);
        await ingestor.Received(1).TryDeleteOrphanAsync("tenants/t1/templates/tpl1/v1.html", CancellationToken.None);
        await ingestor.Received(1).TryDeleteOrphanAsync("tenants/t1/templates/tpl1/v2.html", CancellationToken.None);
    }

    [Fact]
    public async Task UploadFont_Should_Reject_Duplicate_Face_Before_Uploading_To_Object_Storage()
    {
        var tenantId = TenantId.New();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.GetRequiredTenantId().Returns(tenantId);

        var repo = Substitute.For<IFontRepository>();
        repo.ExistsBySlugAsync(Arg.Any<FontSlug>(), Arg.Any<CancellationToken>()).Returns(false);
        repo.ExistsByFaceAsync("Sarabun", 400, "normal", Arg.Any<CancellationToken>()).Returns(true);

        var ingestor = Substitute.For<IFontAssetIngestor>();
        var handler = new UploadFontCommandHandler(
            tenantContext,
            repo,
            ingestor,
            Substitute.For<IAuthoringCacheInvalidator>(),
            Substitute.For<IUnitOfWork>());

        await using var fontStream = new MemoryStream([0x00, 0x01, 0x00, 0x00]);
        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new UploadFontCommand
            {
                Slug = "sarabun-new-slug",
                FamilyName = "Sarabun",
                Weight = 400,
                Style = "normal",
                FileName = "Sarabun.ttf",
                FileContent = fontStream,
            },
            CancellationToken.None));

        await ingestor.DidNotReceive().ValidateAndUploadAsync(
            Arg.Any<Guid>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UploadFont_Should_Run_Compensating_Storage_Delete_When_UnitOfWork_Commit_Fails()
    {
        var tenantId = TenantId.New();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.GetRequiredTenantId().Returns(tenantId);

        var repo = Substitute.For<IFontRepository>();
        repo.ExistsBySlugAsync(Arg.Any<FontSlug>(), Arg.Any<CancellationToken>()).Returns(false);
        repo.ExistsByFaceAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        const string storedKey = "tenants/t/fonts/f-sarabun.ttf";
        var ingestor = Substitute.For<IFontAssetIngestor>();
        ingestor.ValidateAndUploadAsync(tenantId.Value, "sarabun-regular", "Sarabun.ttf", Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(new StoredFontAsset
            {
                FontId = Guid.CreateVersion7(),
                FileExtension = "ttf",
                StorageKey = storedKey,
                Sha256Hex = new string('d', 64),
                UploadedAt = FixedTime,
            });

        var uow = Substitute.For<IUnitOfWork>();
        uow.CommitAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Simulated DB crash"));

        var handler = new UploadFontCommandHandler(
            tenantContext,
            repo,
            ingestor,
            Substitute.For<IAuthoringCacheInvalidator>(),
            uow);

        await using var fontStream = new MemoryStream([0x00, 0x01, 0x00, 0x00]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new UploadFontCommand
            {
                Slug = "sarabun-regular",
                FamilyName = "Sarabun",
                Weight = 400,
                Style = "normal",
                FileName = "Sarabun.ttf",
                FileContent = fontStream,
            },
            CancellationToken.None));

        await ingestor.Received(1).DeleteBestEffortAsync(storedKey, CancellationToken.None);
    }

    [Fact]
    public async Task TemplateAuthoringPolicy_Should_Enforce_Quota_And_Verify_Dataset_Aliases()
    {
        var tenantId = Guid.CreateVersion7();
        var quotaReader = Substitute.For<ITenantQuotaReader>();
        quotaReader.GetQuotaAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns(new TenantQuotaDto
            {
                MaxTemplatesPerTenant = 5,
                MaxDocumentsPerMonth = 1000,
                MaxBatchItems = 100,
                MaxStorageMb = 1024,
                RetentionDays = 90,
            });

        var aliasLookup = Substitute.For<IDatasetAliasLookup>();
        aliasLookup.GetExistingAliasesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<string>(["sales"], StringComparer.Ordinal));

        var policy = new TemplateAuthoringPolicy(quotaReader, aliasLookup);

        var quotaEx = await Assert.ThrowsAsync<ForbiddenException>(() =>
            policy.EnsureTemplateQuotaAvailableAsync(tenantId, activeTemplateCount: 5, CancellationToken.None));
        Assert.Equal(ErrorCodes.QuotaExceeded, quotaEx.ErrorCode);

        var missingAliasEx = await Assert.ThrowsAsync<DomainValidationException>(() =>
            policy.ParseAndVerifyBindingsAsync(
                [new DatasetBindingDto { Alias = "ghost_dataset", ParameterMap = new Dictionary<string, string>() }],
                CancellationToken.None));
        Assert.Contains("ghost_dataset", missingAliasEx.Message, StringComparison.Ordinal);
    }
}
