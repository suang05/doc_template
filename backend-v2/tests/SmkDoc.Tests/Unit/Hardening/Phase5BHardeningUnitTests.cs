using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SmkDoc.Api.Middleware;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.AddTemplateVersion;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Rendering;
using Xunit;
using ZiggyCreatures.Caching.Fusion;

namespace SmkDoc.Tests.Unit.Hardening;

public sealed class Phase5BHardeningUnitTests
{
    [Fact]
    public async Task DocxRenderEngine_Supports_Nested_If_Inside_For_Loop_With_Zero_OpenXml_Errors()
    {
        await using var templateStream = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(templateStream, WordprocessingDocumentType.Document, autoSave: true))
        {
            var mainPart = doc.AddMainDocumentPart();
            var table = new Table(
                new TableProperties(),
                new TableGrid(new GridColumn()),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ for item in items }}"))))),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ item.name }} {{ if item.vip }}[VIP]{{ end }}"))))),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ end }}"))))));
            mainPart.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(table, new Paragraph()));
            mainPart.Document.Save();
        }

        templateStream.Position = 0;
        var engine = new DocxRenderEngine();
        await using var output = new MemoryStream();
        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = new BoundDataContext
                {
                    RootVariables = new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["items"] = new List<object?>
                        {
                            new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "Alpha", ["vip"] = true },
                            new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "Beta", ["vip"] = false },
                        },
                    },
                    Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(StringComparer.Ordinal),
                    StrictVariables = false,
                },
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Docx,
                TenantFonts = [],
            },
            output,
            CancellationToken.None);

        output.Position = 0;
        using var rendered = WordprocessingDocument.Open(output, isEditable: false);
        var errors = new OpenXmlValidator().Validate(rendered).ToList();
        Assert.Empty(errors);

        var rows = rendered.MainDocumentPart!.Document.Body!.Descendants<TableRow>().Select(r => r.InnerText.Trim()).ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal("Alpha [VIP]", rows[0]);
        Assert.Equal("Beta", rows[1]);
    }

    [Fact]
    public async Task XlsxRenderEngine_Supports_Nested_If_And_Preserves_Numeric_And_Formula_Cells_In_Looped_Rows()
    {
        await using var templateStream = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Invoice");
            ws.Cell(1, 1).Value = "{{ for item in items }}";
            ws.Cell(2, 1).Value = "{{ item.name }}{{ if item.vip }}*{{ end }}";
            ws.Cell(2, 2).Value = "{{ item.qty }}";
            ws.Cell(2, 3).Value = 100; // static numeric literal cell
            ws.Cell(2, 4).FormulaA1 = "=B2*C2"; // relative formula cell
            ws.Cell(3, 1).Value = "{{ end }}";
            wb.SaveAs(templateStream);
        }

        templateStream.Position = 0;
        var engine = new XlsxRenderEngine();
        await using var output = new MemoryStream();
        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = new BoundDataContext
                {
                    RootVariables = new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["items"] = new List<object?>
                        {
                            new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "Pen", ["qty"] = 2m, ["vip"] = true },
                            new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "Book", ["qty"] = 5m, ["vip"] = false },
                        },
                    },
                    Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(StringComparer.Ordinal),
                    StrictVariables = false,
                },
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Xlsx,
                TenantFonts = [],
            },
            output,
            CancellationToken.None);

        output.Position = 0;
        using var rendered = new XLWorkbook(output);
        var sheet = rendered.Worksheet("Invoice");

        Assert.Equal("Pen*", sheet.Cell(1, 1).GetString());
        Assert.Equal(2d, sheet.Cell(1, 2).GetDouble());
        Assert.Equal(100d, sheet.Cell(1, 3).GetDouble());
        Assert.True(sheet.Cell(1, 4).HasFormula);
        Assert.Equal(200d, sheet.Cell(1, 4).GetDouble());

        Assert.Equal("Book", sheet.Cell(2, 1).GetString());
        Assert.Equal(5d, sheet.Cell(2, 2).GetDouble());
        Assert.Equal(100d, sheet.Cell(2, 3).GetDouble());
        Assert.True(sheet.Cell(2, 4).HasFormula);
        Assert.Equal(500d, sheet.Cell(2, 4).GetDouble());
    }

    [Fact]
    public async Task DataBindingEngine_Applies_LocalRef_And_AllOf_Defaults_And_Invalidates_Versioned_Dataset_Cache()
    {
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var cache = sp.GetRequiredService<HybridCache>();
        var invalidator = new DatasetCacheInvalidator(cache);

        var tenantId = Guid.CreateVersion7();
        var datasetId = Guid.CreateVersion7();
        long currentVersion = 1;
        var port = Substitute.For<IDatasetExecutionPort>();
        port.FindDescriptorByAliasAsync("rates", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<DatasetCacheDescriptor?>(new DatasetCacheDescriptor(datasetId, currentVersion, 60)));
        port.ExecuteByAliasAsync(tenantId, "rates", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new DatasetExecutionResult([new Dictionary<string, object?> { ["ver"] = currentVersion }])));

        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "$defs": {
                "addressDef": {
                  "type": "object",
                  "properties": { "country": { "type": "string", "default": "TH" } }
                },
                "metaDef": {
                  "type": "object",
                  "properties": { "currency": { "type": "string", "default": "THB" } }
                }
              },
              "type": "object",
              "allOf": [{ "$ref": "#/$defs/metaDef" }],
              "properties": {
                "address": { "$ref": "#/$defs/addressDef" }
              }
            }
            """;

        var engine = new DataBindingEngine(port, cache);
        var input = new DataBindingInput
        {
            TenantId = tenantId,
            VariablesUtf8 = """{"address":{}}"""u8.ToArray(),
            VariableSchemaJson = schema,
            DatasetBindings = [new DatasetBindingDto { Alias = "rates" }],
            IsPreviewMode = false,
        };

        var bound1 = await engine.BindAsync(input, CancellationToken.None);
        Assert.Equal("THB", bound1.RootVariables["currency"]);
        var address = Assert.IsType<Dictionary<string, object?>>(bound1.RootVariables["address"]);
        Assert.Equal("TH", address["country"]);
        Assert.Equal(1L, bound1.Datasets["rates"][0]["ver"]);

        // Same version -> hits cache (still 1 DB execution)
        await engine.BindAsync(input, CancellationToken.None);
        await port.Received(1).ExecuteByAliasAsync(tenantId, "rates", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>());

        // Version bump -> immediate 0ms staleness cache miss
        currentVersion = 2;
        var bound2 = await engine.BindAsync(input, CancellationToken.None);
        Assert.Equal(2L, bound2.Datasets["rates"][0]["ver"]);
        await port.Received(2).ExecuteByAliasAsync(tenantId, "rates", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>());

        // Tag eviction -> evicts v2 entry cleanly
        await invalidator.InvalidateDatasetAsync(tenantId, datasetId, CancellationToken.None);
        await engine.BindAsync(input, CancellationToken.None);
        await port.Received(3).ExecuteByAliasAsync(tenantId, "rates", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GlobalExceptionHandler_Maps_Internal_OperationCanceled_To_504_Or_500_And_ClientAbort_To_499()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);

        // 1. Internal TaskCanceledException (RequestAborted == false) -> 504 GATEWAY_TIMEOUT
        var ctx504 = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        await handler.TryHandleAsync(ctx504, new TaskCanceledException("Internal HttpClient timeout"), CancellationToken.None);
        Assert.Equal(StatusCodes.Status504GatewayTimeout, ctx504.Response.StatusCode);
        ctx504.Response.Body.Position = 0;
        using var doc504 = await JsonDocument.ParseAsync(ctx504.Response.Body);
        Assert.Equal("GATEWAY_TIMEOUT", doc504.RootElement.GetProperty("errorCode").GetString());

        // 2. Internal OperationCanceledException (RequestAborted == false) -> 500 INTERNAL_ERROR (never 499)
        var ctx500 = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        await handler.TryHandleAsync(ctx500, new OperationCanceledException("Internal token canceled"), CancellationToken.None);
        Assert.Equal(StatusCodes.Status500InternalServerError, ctx500.Response.StatusCode);

        // 3. Client disconnect (RequestAborted == true) -> 499
        using var abortCts = new CancellationTokenSource();
        await abortCts.CancelAsync();
        var ctx499 = new DefaultHttpContext { RequestAborted = abortCts.Token, Response = { Body = new MemoryStream() } };
        await handler.TryHandleAsync(ctx499, new OperationCanceledException("Client disconnected"), CancellationToken.None);
        Assert.Equal(499, ctx499.Response.StatusCode);
    }

    [Fact]
    public void PostgresOptionsValidator_Rejects_Identical_Runtime_And_Migrator_Roles()
    {
        var validator = new PostgresOptionsValidator();

        var fail = validator.Validate(
            name: null,
            new PostgresOptions
            {
                DefaultConnection = "Host=localhost;Database=smk;Username=smk_migrator;Password=x",
                MigratorConnection = "Host=localhost;Database=smk;Username=smk_migrator;Password=y",
            });
        Assert.True(fail.Failed);

        var ok = validator.Validate(
            name: null,
            new PostgresOptions
            {
                DefaultConnection = "Host=localhost;Database=smk;Username=smk_app;Password=x",
                MigratorConnection = "Host=localhost;Database=smk;Username=smk_migrator;Password=y",
            });
        Assert.True(ok.Succeeded);
    }

    [Fact]
    public void DocumentJob_Rejects_Duplicate_DocumentRef_And_Clears_ArchiveKeys_On_Retry()
    {
        var now = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        var tenantId = TenantId.New();

        var ex = Assert.Throws<DomainValidationException>(() => DocumentJob.Create(
            new DocumentJobCreationInput
            {
                TenantId = tenantId,
                TemplateId = Guid.CreateVersion7(),
                TemplateVersionNumber = 1,
                OutputFormat = OutputFormat.Pdf,
                BundleAsZip = true,
                Items =
                [
                    new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "INV-001", VariablesJson = "{}" },
                    new DocumentJobItemSpec { ItemIndex = 1, DocumentRef = "inv-001", VariablesJson = "{}" },
                ],
            },
            now));
        Assert.Contains(ex.Errors, e => e.JsonPointer == "/items/1/documentRef");

        var job = DocumentJob.Create(
            new DocumentJobCreationInput
            {
                TenantId = tenantId,
                TemplateId = Guid.CreateVersion7(),
                TemplateVersionNumber = 1,
                OutputFormat = OutputFormat.Pdf,
                BundleAsZip = true,
                Items =
                [
                    new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "INV-001", VariablesJson = "{}" },
                    new DocumentJobItemSpec { ItemIndex = 1, DocumentRef = "INV-002", VariablesJson = "{}" },
                ],
            },
            now);
        job.RecordItemSucceeded(0, Guid.CreateVersion7(), 10, now);
        job.RecordItemFailed(1, ErrorCodes.SchemaValidationFailed, "Missing field", 12, now);
        job.Complete("tenants/t/jobs/j/archive.zip", "tenants/t/jobs/j/manifest.json", now);

        Assert.NotNull(job.ArchiveStorageKey);
        job.RequeueFailedItemsForRetry(now.AddMinutes(1));
        Assert.Null(job.ArchiveStorageKey);
        Assert.Null(job.ManifestStorageKey);
        Assert.Equal(DocumentJobStatus.Queued, job.Status);
    }

    [Fact]
    public async Task AddTemplateVersion_Rejects_Stale_IfMatch_Version_Before_Uploading_To_Storage()
    {
        var now = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        var tenantId = TenantId.New();
        var template = Template.CreateWithId(
            TemplateId.New(),
            new TemplateCreationInput
            {
                TenantId = tenantId,
                Slug = TemplateSlug.Create("invoice"),
                Name = "Invoice",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = "tenants/t/templates/x/v1/template.html",
                    Sha256 = Sha256Hash.Create(new string('a', 64)),
                    VariableSchemaJson = "{}",
                },
            },
            now);

        var ctx = Substitute.For<ITenantContext>();
        ctx.GetRequiredTenantId().Returns(tenantId);
        var repo = Substitute.For<ITemplateRepository>();
        repo.FindByIdWithVersionsAsync(template.Id, Arg.Any<CancellationToken>()).Returns(template);
        var ingestor = Substitute.For<ITemplateAssetIngestor>();
        var handler = new AddTemplateVersionCommandHandler(ctx, repo, ingestor, Substitute.For<IUnitOfWork>());

        await using var ms = new MemoryStream(Encoding.UTF8.GetBytes("<p>v2</p>"));
        await Assert.ThrowsAsync<ConcurrencyVersionMismatchException>(() => handler.Handle(
            new AddTemplateVersionCommand
            {
                TemplateId = template.Id.Value,
                FileName = "v2.html",
                FileContent = ms,
                ExpectedVersion = 99,
            },
            CancellationToken.None));

        await ingestor.DidNotReceive().ScanHashAndUploadAsync(Arg.Any<TemplateAssetUploadInput>(), Arg.Any<CancellationToken>());
    }
}
