using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Authoring;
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
        var ingestor = new TemplateAssetIngestor(storage, new FakeTimeProvider(FixedTime));

        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(html));
        await using var result = await ingestor.InspectAndSpoolAsync(source, "invoice.html", null, CancellationToken.None);

        Assert.Equal(TemplateFormat.Html, result.Format);
        Assert.Contains("customer.name", result.DiscoveredVariables);
        Assert.Contains("datasets.sales_summary.total", result.DiscoveredVariables);
        Assert.Contains("items", result.DiscoveredVariables);
        Assert.DoesNotContain("item.sku", result.DiscoveredVariables);
        Assert.DoesNotContain("math.round", result.DiscoveredVariables);
    }

    [Fact]
    public async Task TemplateAssetIngestor_Should_Reject_ZipBomb_High_Compression_Ratio()
    {
        await using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml", CompressionLevel.SmallestSize);
            await using var entryStream = await entry.OpenAsync(CancellationToken.None);
            var zeroes = new byte[2 * 1024 * 1024]; // Compresses ~1000:1 -> trips 100:1 zip-bomb guard
            await entryStream.WriteAsync(zeroes, CancellationToken.None);
        }

        zipStream.Position = 0;
        var ingestor = new TemplateAssetIngestor(Substitute.For<IStoragePort>(), new FakeTimeProvider(FixedTime));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.InspectAndSpoolAsync(zipStream, "bomb.docx", null, CancellationToken.None));

        Assert.Contains("ratio", ex.Message, StringComparison.OrdinalIgnoreCase);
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
        var ingestor = new TemplateAssetIngestor(Substitute.For<IStoragePort>(), new FakeTimeProvider(FixedTime));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.InspectAndSpoolAsync(zipStream, "xxe.docx", null, CancellationToken.None));

        Assert.Contains("XXE", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuditStoredTemplateAsync_Should_Fail_With_UndeclaredTemplateVariable_When_Variable_Missing_From_Schema()
    {
        var html = "<p>{{ customer.name }} / {{ customer.taxId }} / {{ datasets.orders.total }}</p>";
        var storage = Substitute.For<IStoragePort>();
        storage.DownloadAsync("k1", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(html))));

        var ingestor = new TemplateAssetIngestor(storage, new FakeTimeProvider(FixedTime));
        var partialSchema = """{"type":"object","properties":{"customer":{"type":"object","properties":{"name":{"type":"string"}}}}}""";
        var bindings = new[] { new DatasetBindingDto { Alias = "orders", ParameterMap = new Dictionary<string, string>() } };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            ingestor.AuditStoredTemplateAsync("k1", TemplateFormat.Html, partialSchema, bindings, CancellationToken.None));

        Assert.Equal(ErrorCodes.UndeclaredTemplateVariable, ex.ErrorCode);
        Assert.Contains(ex.Errors, e => e.Detail.Contains("customer.taxId", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValidatePayloadAsync_Should_Evaluate_Draft_2020_12_JsonSchema()
    {
        var ingestor = new TemplateAssetIngestor(Substitute.For<IStoragePort>(), new FakeTimeProvider(FixedTime));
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
        var ingestor = new FontAssetIngestor(storage, new FakeTimeProvider(FixedTime));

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
}
