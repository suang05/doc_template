using System.Text;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.CreateTemplate;
using SmkDoc.Application.Features.Authoring.UploadFont;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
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
        repo.GetTenantMaxTemplatesLimitAsync(Arg.Any<CancellationToken>()).Returns(100);
        repo.CountActiveAsync(Arg.Any<CancellationToken>()).Returns(0);

        var ingestor = Substitute.For<ITemplateAssetIngestor>();
        ingestor.InspectAndSpoolAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<TemplateFormat?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new IngestedTemplateAsset
            {
                Format = TemplateFormat.Html,
                FileExtension = "html",
                ContentType = "text/html; charset=utf-8",
                Sha256Hex = new string('c', 64),
                FileSizeBytes = 25,
                DiscoveredVariables = ["customer.name"],
                SuggestedVariableSchemaJson = """{"type":"object"}""",
                SpoolStream = new MemoryStream(Encoding.UTF8.GetBytes("<p>{{ customer.name }}</p>")),
                IngestedAt = FixedTime,
            }));

        string? uploadedKey = null;
        var storage = Substitute.For<IStoragePort>();
        storage.UploadAsync(Arg.Do<string>(k => uploadedKey = k), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var uow = Substitute.For<IUnitOfWork>();
        uow.CommitAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("Simulated DB crash"));

        var handler = new CreateTemplateCommandHandler(tenantContext, repo, ingestor, storage, uow);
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

        Assert.NotNull(uploadedKey);
        await storage.Received(1).DeleteAsync(uploadedKey!, CancellationToken.None);
    }

    [Fact]
    public async Task UploadFont_Should_Run_Compensating_Storage_Delete_When_UnitOfWork_Commit_Fails()
    {
        var tenantId = TenantId.New();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.GetRequiredTenantId().Returns(tenantId);

        var repo = Substitute.For<IFontRepository>();
        repo.ExistsBySlugAsync(Arg.Any<FontSlug>(), Arg.Any<CancellationToken>()).Returns(false);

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
}
