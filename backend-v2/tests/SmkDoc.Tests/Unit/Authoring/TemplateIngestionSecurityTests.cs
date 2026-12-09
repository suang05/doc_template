using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Minio;
using Minio.DataModel.Args;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Storage;
using Xunit;

namespace SmkDoc.Tests.Unit.Authoring;

public sealed class TemplateIngestionSecurityTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HybridSpoolStream_Should_Stay_In_Memory_Under_64KB_And_Spill_To_TempFile_Over_64KB()
    {
        var smallBytes = Encoding.UTF8.GetBytes("<h1>{{ customer.name }}</h1>");
        await using (var smallSpool = new HybridSpoolStream())
        {
            await using var src = new MemoryStream(smallBytes);
            await smallSpool.CopyFromAsync(src, 1024 * 1024, CancellationToken.None);

            Assert.False(smallSpool.IsSpilledToDisk);
            Assert.Equal(smallBytes.Length, smallSpool.Length);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(smallBytes)), smallSpool.Sha256Hex);
        }

        var largeBytes = new byte[96 * 1024];
        RandomNumberGenerator.Fill(largeBytes);
        await using (var largeSpool = new HybridSpoolStream())
        {
            await using var src = new MemoryStream(largeBytes);
            await largeSpool.CopyFromAsync(src, 1024 * 1024, CancellationToken.None);

            Assert.True(largeSpool.IsSpilledToDisk);
            Assert.Equal(largeBytes.Length, largeSpool.Length);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(largeBytes)), largeSpool.Sha256Hex);

            largeSpool.Rewind();
            Assert.Equal(0, largeSpool.Position);
            var readBack = new byte[largeBytes.Length];
            await largeSpool.ReadExactlyAsync(readBack, CancellationToken.None);
            Assert.Equal(largeBytes, readBack);
        }
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Extract_Html_Scriban_Variables_Ignoring_Loops_And_Builtins()
    {
        var html =
            """
            <html>
            <body>
              <h1>{{ customer.name }}</h1>
              <p>{{ datasets.sales_summary.total | math.round 2 }}</p>
              {{ for item in items }}
                <span>{{ item.sku }} - {{ item.amount }}</span>
              {{ end }}
            </body>
            </html>
            """;

        var storage = Substitute.For<IStoragePort>();
        var ingestor = CreateIngestor(storage);

        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(html));
        var result = await ingestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = Guid.CreateVersion7(),
                TemplateId = Guid.CreateVersion7(),
                VersionId = Guid.CreateVersion7(),
                FileName = "invoice.html",
                FileContent = source,
            },
            CancellationToken.None);

        Assert.Equal(TemplateFormat.Html, result.Format);
        Assert.Contains("customer.name", result.DiscoveredVariables);
        Assert.Contains("datasets.sales_summary.total", result.DiscoveredVariables);
        Assert.Contains("items", result.DiscoveredVariables);
        Assert.DoesNotContain("item.sku", result.DiscoveredVariables);
        Assert.DoesNotContain("math.round", result.DiscoveredVariables);
        await storage.Received(1).UploadAsync(result.StorageKey, Arg.Any<Stream>(), result.ContentType, CancellationToken.None);
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Reject_ZipBomb_High_Compression_Ratio_Before_Upload()
    {
        await using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml", CompressionLevel.SmallestSize);
            await using var entryStream = await entry.OpenAsync(CancellationToken.None);
            var zeroes = new byte[2 * 1024 * 1024];
            await entryStream.WriteAsync(zeroes, CancellationToken.None);
        }

        zipStream.Position = 0;
        var storage = Substitute.For<IStoragePort>();
        var ingestor = CreateIngestor(storage);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.ScanHashAndUploadAsync(
                new TemplateAssetUploadInput
                {
                    TenantId = Guid.CreateVersion7(),
                    TemplateId = Guid.CreateVersion7(),
                    VersionId = Guid.CreateVersion7(),
                    FileName = "bomb.docx",
                    FileContent = zipStream,
                },
                CancellationToken.None));

        Assert.Contains("ratio", ex.Message, StringComparison.OrdinalIgnoreCase);
        await storage.DidNotReceive().UploadAsync(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Reject_Xxe_Doctype_Inside_OpenXml_Entry()
    {
        await using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml", CompressionLevel.NoCompression);
            await using var entryStream = await entry.OpenAsync(CancellationToken.None);
            await using var writer = new StreamWriter(entryStream, Encoding.UTF8);
            await writer.WriteAsync("""<?xml version="1.0"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///etc/passwd">]><doc>&xxe;</doc>""");
        }

        zipStream.Position = 0;
        var ingestor = CreateIngestor(Substitute.For<IStoragePort>());

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.ScanHashAndUploadAsync(
                new TemplateAssetUploadInput
                {
                    TenantId = Guid.CreateVersion7(),
                    TemplateId = Guid.CreateVersion7(),
                    VersionId = Guid.CreateVersion7(),
                    FileName = "xxe.docx",
                    FileContent = zipStream,
                },
                CancellationToken.None));

        Assert.Contains("XXE", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuditStoredTemplateAsync_Should_Fail_With_UndeclaredTemplateVariable_When_Variable_Missing_From_Schema()
    {
        var html = "<p>{{ customer.name }} / {{ customer.taxId }} / {{ datasets.orders.total }}</p>";
        var storage = Substitute.For<IStoragePort>();
        storage.DownloadAsync("k1", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(html))));

        var ingestor = CreateIngestor(storage);
        var partialSchema = """{"type":"object","properties":{"customer":{"type":"object","properties":{"name":{"type":"string"}}}}}""";
        var bindings = new[] { new DatasetBindingDto { Alias = "orders", ParameterMap = new Dictionary<string, string>() } };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.AuditStoredTemplateAsync(
                new TemplatePublishAuditInput
                {
                    StorageKey = "k1",
                    Format = TemplateFormat.Html,
                    VariableSchemaJson = partialSchema,
                    DatasetBindings = bindings,
                },
                CancellationToken.None));

        Assert.Equal(ErrorCodes.UndeclaredTemplateVariable, ex.ErrorCode);
        Assert.Contains(ex.Errors, e => e.Detail.Contains("customer.taxId", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValidatePayloadAsync_Should_Evaluate_Draft_2020_12_JsonSchema()
    {
        var ingestor = CreateIngestor(Substitute.For<IStoragePort>());
        var schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["invoiceNo"],
              "properties": {
                "invoiceNo": { "type": "string", "minLength": 3 },
                "amount": { "type": "number", "minimum": 0 }
              }
            }
            """;

        var ok = await ingestor.ValidatePayloadAsync(schema, """{"invoiceNo":"INV-001","amount":125.5}""", CancellationToken.None);
        Assert.True(ok.Valid);
        Assert.Empty(ok.Errors);

        var bad = await ingestor.ValidatePayloadAsync(schema, """{"amount":-5}""", CancellationToken.None);
        Assert.False(bad.Valid);
        Assert.NotEmpty(bad.Errors);
    }

    [Fact]
    public async Task FontAssetIngestor_Should_Validate_Ttf_Magic_Bytes_And_Reject_Spoofed_Payload()
    {
        var storage = Substitute.For<IStoragePort>();
        var ingestor = new FontAssetIngestor(storage, new FakeTimeProvider(FixedTime), NullLogger<FontAssetIngestor>.Instance);

        var validTtf = new byte[] { 0x00, 0x01, 0x00, 0x00, 0x10, 0x20, 0x30, 0x40 };
        await using (var validStream = new MemoryStream(validTtf))
        {
            var stored = await ingestor.ValidateAndUploadAsync(Guid.CreateVersion7(), "sarabun-regular", "Sarabun.ttf", validStream, CancellationToken.None);
            Assert.Equal("ttf", stored.FileExtension);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(validTtf)), stored.Sha256Hex);
        }

        var spoofed = Encoding.UTF8.GetBytes("NOT_A_FONT_FILE");
        await using (var invalidStream = new MemoryStream(spoofed))
        {
            var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
                ingestor.ValidateAndUploadAsync(Guid.CreateVersion7(), "fake-font", "fake.ttf", invalidStream, CancellationToken.None));
            Assert.Equal(ErrorCodes.UnsupportedFormat, ex.ErrorCode);
        }
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Extract_Scriban_For_Loop_Across_Docx_Paragraphs_And_Reject_Unclosed_Block()
    {
        var storage = Substitute.For<IStoragePort>();
        var ingestor = CreateIngestor(storage);

        await using var validDocx = BuildDocxStream(
            "{{ customer.name }}",
            "{{ for item in items }}",
            "{{ item.sku }} - {{ item.amount }}",
            "{{ end }}");

        var result = await ingestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = Guid.CreateVersion7(),
                TemplateId = Guid.CreateVersion7(),
                VersionId = Guid.CreateVersion7(),
                FileName = "invoice.docx",
                FileContent = validDocx,
            },
            CancellationToken.None);

        Assert.Equal(TemplateFormat.Docx, result.Format);
        Assert.Contains("customer.name", result.DiscoveredVariables);
        Assert.Contains("items", result.DiscoveredVariables);
        Assert.DoesNotContain("item.sku", result.DiscoveredVariables);

        await using var brokenDocx = BuildDocxStream("{{ for item in items }}", "{{ item.sku }}");
        await Assert.ThrowsAsync<DomainValidationException>(() => ingestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = Guid.CreateVersion7(),
                TemplateId = Guid.CreateVersion7(),
                VersionId = Guid.CreateVersion7(),
                FileName = "broken.docx",
                FileContent = brokenDocx,
            },
            CancellationToken.None));
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Extract_Scriban_For_Loop_Across_Xlsx_Cells_And_Reject_Unclosed_Block()
    {
        var storage = Substitute.For<IStoragePort>();
        var ingestor = CreateIngestor(storage);

        await using var validXlsx = BuildXlsxStream(
            (1, 1, "{{ customer.name }}"),
            (2, 1, "{{ for item in items }}"),
            (2, 2, "{{ item.price }}"),
            (3, 1, "{{ end }}"));

        var result = await ingestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = Guid.CreateVersion7(),
                TemplateId = Guid.CreateVersion7(),
                VersionId = Guid.CreateVersion7(),
                FileName = "report.xlsx",
                FileContent = validXlsx,
            },
            CancellationToken.None);

        Assert.Equal(TemplateFormat.Xlsx, result.Format);
        Assert.Contains("customer.name", result.DiscoveredVariables);
        Assert.Contains("items", result.DiscoveredVariables);
        Assert.DoesNotContain("item.price", result.DiscoveredVariables);

        await using var brokenXlsx = BuildXlsxStream((1, 1, "{{ for item in items }}"), (1, 2, "{{ item.price }}"));
        await Assert.ThrowsAsync<DomainValidationException>(() => ingestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = Guid.CreateVersion7(),
                TemplateId = Guid.CreateVersion7(),
                VersionId = Guid.CreateVersion7(),
                FileName = "broken.xlsx",
                FileContent = brokenXlsx,
            },
            CancellationToken.None));
    }

    [Fact]
    public async Task AuditStoredTemplateAsync_Should_Support_Draft_2020_12_Refs_Combinators_And_Array_Items()
    {
        const string html = "<p>{{ customer.address.city }} / {{ invoice.taxId }} / {{ items.sku }}</p>";
        var storage = Substitute.For<IStoragePort>();
        storage.DownloadAsync("k-ref", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(html))));

        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "$defs": {
                "addressDef": {
                  "type": "object",
                  "properties": { "city": { "type": "string" } }
                },
                "taxDef": {
                  "type": "object",
                  "properties": { "taxId": { "type": "string" } }
                }
              },
              "type": "object",
              "properties": {
                "customer": {
                  "type": "object",
                  "properties": {
                    "address": { "$ref": "#/$defs/addressDef" }
                  }
                },
                "invoice": {
                  "allOf": [{ "$ref": "#/$defs/taxDef" }]
                },
                "items": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": { "sku": { "type": "string" } }
                  }
                }
              }
            }
            """;

        var ingestor = CreateIngestor(storage);
        var ex = await Record.ExceptionAsync(() => ingestor.AuditStoredTemplateAsync(
            new TemplatePublishAuditInput
            {
                StorageKey = "k-ref",
                Format = TemplateFormat.Html,
                VariableSchemaJson = schema,
                DatasetBindings = [],
            },
            CancellationToken.None));

        Assert.Null(ex);
    }

    [Fact]
    public async Task MinioStorageAdapter_DownloadAsync_Should_Translate_HttpRequestException_To_ExternalServiceException()
    {
        var minioClient = Substitute.For<IMinioClient>();
        minioClient.GetObjectAsync(Arg.Any<GetObjectArgs>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("MinIO unreachable"));

        using var adapter = new MinioStorageAdapter(
            minioClient,
            Options.Create(new MinioOptions { BucketName = "smk-docs", Endpoint = "127.0.0.1:9000", AccessKey = "a", SecretKey = "b" }),
            MinioResiliencePipeline.Create(),
            NullLogger<MinioStorageAdapter>.Instance);

        await Assert.ThrowsAsync<ExternalServiceException>(() =>
            adapter.DownloadAsync("tenants/t/templates/x/v1.html", CancellationToken.None));
    }

    private static MemoryStream BuildDocxStream(params string[] paragraphs)
    {
        var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, autoSave: true))
        {
            var mainPart = doc.AddMainDocumentPart();
            var body = new Body();
            foreach (var text in paragraphs)
            {
                body.AppendChild(new Paragraph(new Run(new Text(text))));
            }

            mainPart.Document = new Document(body);
            mainPart.Document.Save();
        }

        ms.Position = 0;
        return ms;
    }

    private static MemoryStream BuildXlsxStream(params (int Row, int Col, string Text)[] cells)
    {
        var ms = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Sheet1");
            foreach (var (row, col, text) in cells)
            {
                ws.Cell(row, col).Value = text;
            }

            wb.SaveAs(ms);
        }

        ms.Position = 0;
        return ms;
    }

    private static TemplateAssetIngestor CreateIngestor(IStoragePort storage) =>
        new(
            storage,
            Substitute.For<IStagedTemplateStore>(),
            new FakeTimeProvider(FixedTime),
            NullLogger<TemplateAssetIngestor>.Instance);
}
