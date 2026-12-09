using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Authoring;

[Collection("PostgresIntegration")]
public sealed class AuthoringRlsAndOpenXmlTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Templates_Versions_And_Fonts_Should_Be_Strictly_Isolated_Under_ForceRls_As_SmkApp()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();

        Tenant tenantA;
        Tenant tenantB;
        using (tenantContext.BeginControlPlaneScope("user:super@smk.local", ActorType.SuperAdmin, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            tenantA = Tenant.Create(TenantSlug.Create("authoring-a"), "Authoring A", TenantQuota.Default(), now);
            tenantB = Tenant.Create(TenantSlug.Create("authoring-b"), "Authoring B", TenantQuota.Default(), now);
            db.Tenants.AddRange(tenantA, tenantB);
            await db.SaveChangesAsync();
        }

        Guid templateAId;
        Guid fontAId;
        using (tenantContext.BeginTenantScope(tenantA.Id, "user:a@authoring-a.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var tplRepo = new TemplateRepository(db);
            var fontRepo = new FontRepository(db);
            var uow = new UnitOfWork(db);

            var tplA = Template.CreateWithId(
                TemplateId.New(),
                new TemplateCreationInput
                {
                    TenantId = tenantA.Id,
                    Slug = TemplateSlug.Create("secret-contract"),
                    Name = "Secret Contract",
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        Format = TemplateFormat.Html,
                        StorageKey = "tenants/a/templates/1/v1.html",
                        Sha256 = Sha256Hash.Create(new string('a', 64)),
                        VariableSchemaJson = "{}",
                    },
                },
                now);
            var fontA = SmkDoc.Domain.Authoring.Font.CreateWithId(
                FontId.New(),
                new FontCreationInput
                {
                    TenantId = tenantA.Id,
                    Slug = FontSlug.Create("sarabun-regular"),
                    FileExt = "ttf",
                    FamilyName = "Sarabun",
                    Weight = 400,
                    Style = "normal",
                    StorageKey = "tenants/a/fonts/f1.ttf",
                    Sha256 = Sha256Hash.Create(new string('f', 64)),
                },
                now);

            tplRepo.Add(tplA);
            fontRepo.Add(fontA);
            await uow.CommitAsync(CancellationToken.None);
            templateAId = tplA.Id.Value;
            fontAId = fontA.Id.Value;
        }

        // Tenant A sees its own template versions
        using (tenantContext.BeginTenantScope(tenantA.Id, "user:a@authoring-a.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var readModel = new AuthoringReadModel(db);
            var versionsA = await readModel.ListVersionsAsync(templateAId, CancellationToken.None);
            Assert.NotNull(versionsA);
            Assert.Single(versionsA!);
        }

        // Tenant B queries via AuthoringReadModel & Repositories -> zero visibility (incl. null for ListVersionsAsync -> 404)
        using (tenantContext.BeginTenantScope(tenantB.Id, "user:b@authoring-b.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var readModel = new AuthoringReadModel(db);
            IFontReadModel fontReadModel = readModel;

            Assert.Null(await readModel.GetByIdAsync(templateAId, CancellationToken.None));
            Assert.Null(await readModel.ListVersionsAsync(templateAId, CancellationToken.None));
            Assert.Null(await fontReadModel.GetByIdAsync(fontAId, CancellationToken.None));

            var tplPage = await readModel.ListAsync(new TemplateListFilter(1, 20, null, null, null), CancellationToken.None);
            var fontPage = await fontReadModel.ListAsync(1, 20, null, CancellationToken.None);
            Assert.Empty(tplPage.Items);
            Assert.Empty(fontPage.Items);
        }
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Extract_Scriban_Variables_From_Real_Docx_And_Xlsx_Archives()
    {
        var ingestor = new TemplateAssetIngestor(
            Substitute.For<IStoragePort>(),
            Substitute.For<IStagedTemplateStore>(),
            new FakeTimeProvider(DateTimeOffset.UtcNow),
            NullLogger<TemplateAssetIngestor>.Instance);

        // 1. Real DOCX via OpenXML SDK
        await using (var docxMem = new MemoryStream())
        {
            using (var doc = WordprocessingDocument.Create(docxMem, WordprocessingDocumentType.Document, true))
            {
                var main = doc.AddMainDocumentPart();
                main.Document = new Document(
                    new Body(
                        new Paragraph(new Run(new Text("Hello {{ customer.fullName }}"))),
                        new Paragraph(new Run(new Text("Total: {{ invoice.grandTotal }}")))));
                main.Document.Save();
            }

            docxMem.Position = 0;
            var docxResult = await ingestor.ScanHashAndUploadAsync(
                new TemplateAssetUploadInput
                {
                    TenantId = Guid.CreateVersion7(),
                    TemplateId = Guid.CreateVersion7(),
                    VersionId = Guid.CreateVersion7(),
                    FileName = "letter.docx",
                    FileContent = docxMem,
                },
                CancellationToken.None);
            Assert.Equal(TemplateFormat.Docx, docxResult.Format);
            Assert.Contains("customer.fullName", docxResult.DiscoveredVariables);
            Assert.Contains("invoice.grandTotal", docxResult.DiscoveredVariables);
        }

        // 2. Real XLSX via ClosedXML
        await using (var xlsxMem = new MemoryStream())
        {
            using (var wb = new XLWorkbook())
            {
                var ws = wb.AddWorksheet("Summary");
                ws.Cell("A1").Value = "{{ report.period }}";
                ws.Cell("B2").Value = "{{ datasets.revenue.total }}";
                wb.SaveAs(xlsxMem);
            }

            xlsxMem.Position = 0;
            var xlsxResult = await ingestor.ScanHashAndUploadAsync(
                new TemplateAssetUploadInput
                {
                    TenantId = Guid.CreateVersion7(),
                    TemplateId = Guid.CreateVersion7(),
                    VersionId = Guid.CreateVersion7(),
                    FileName = "summary.xlsx",
                    FileContent = xlsxMem,
                },
                CancellationToken.None);
            Assert.Equal(TemplateFormat.Xlsx, xlsxResult.Format);
            Assert.Contains("report.period", xlsxResult.DiscoveredVariables);
            Assert.Contains("datasets.revenue.total", xlsxResult.DiscoveredVariables);
        }
    }
}

[Collection("RedisIntegration")]
public sealed class StagedTemplateRedisIntegrationTests(RedisIntegrationFixture fixture)
{
    [Fact]
    public async Task RedisStagedTemplateStore_Should_Persist_Read_And_Delete_Ephemeral_Session()
    {
        using var cache = new RedisCache(Options.Create(new RedisCacheOptions { Configuration = fixture.ConnectionString }));
        var store = new RedisStagedTemplateStore(cache, TimeProvider.System);

        var tenantId = Guid.CreateVersion7();
        var stagedId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var record = new StagedTemplateRecord
        {
            StagedId = stagedId,
            TenantId = tenantId,
            FileName = "quote.html",
            Format = TemplateFormat.Html.ToString(),
            FileExtension = "html",
            ContentType = "text/html; charset=utf-8",
            TempStorageKey = $"tenants/{tenantId}/staged/{stagedId}.html",
            FileSizeBytes = 128,
            Sha256Hex = new string('e', 64),
            DiscoveredVariables = ["customer.name"],
            SuggestedVariableSchema = """{"type":"object"}""",
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(30),
        };

        await store.SaveAsync(record, CancellationToken.None);
        var loaded = await store.GetAsync(tenantId, stagedId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(record.TempStorageKey, loaded!.TempStorageKey);
        Assert.Equal(["customer.name"], loaded.DiscoveredVariables);

        await store.DeleteAsync(tenantId, stagedId, CancellationToken.None);
        Assert.Null(await store.GetAsync(tenantId, stagedId, CancellationToken.None));
    }

    [Fact]
    public async Task RedisStagedTemplateStore_Should_FailFast_With_503_ExternalServiceException_When_Redis_Unreachable()
    {
        using var deadCache = new RedisCache(Options.Create(new RedisCacheOptions
        {
            Configuration = "127.0.0.1:1,abortConnect=false,connectTimeout=250,syncTimeout=250,asyncTimeout=250",
        }));
        var store = new RedisStagedTemplateStore(deadCache, TimeProvider.System);

        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() =>
            store.GetAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), CancellationToken.None));

        Assert.Equal(ErrorCodes.ExternalServiceUnavailable, ex.ErrorCode);
    }
}
