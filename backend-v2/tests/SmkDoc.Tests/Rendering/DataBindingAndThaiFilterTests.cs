using System.Text;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Rendering;
using Xunit;
using ZiggyCreatures.Caching.Fusion;

namespace SmkDoc.Tests.Rendering;

public sealed class DataBindingAndThaiFilterTests
{
    [Theory]
    [InlineData(0, "ศูนย์บาทถ้วน")]
    [InlineData(1, "หนึ่งบาทถ้วน")]
    [InlineData(11, "สิบเอ็ดบาทถ้วน")]
    [InlineData(21, "ยี่สิบเอ็ดบาทถ้วน")]
    [InlineData(1250.50, "หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์")]
    [InlineData(-45.25, "ลบสี่สิบห้าบาทยี่สิบห้าสตางค์")]
    [InlineData(1000001, "หนึ่งล้านเอ็ดบาทถ้วน")]
    public void ThaiBahtTextFormatter_Should_Convert_Decimal_Amounts_Accurately(decimal amount, string expected)
    {
        Assert.Equal(expected, ThaiBahtTextFormatter.Format(amount));
    }

    [Fact]
    public void ThaiTextNormalizer_Should_Normalize_Decomposed_SaraAm_To_Nfc()
    {
        const string decomposed = "ค\u0E4D\u0E32"; // ค + ํ + า
        const string expectedNfc = "คำ";           // ค + ำ
        var normalized = ThaiTextNormalizer.NormalizeToNfc(decomposed);

        Assert.Equal(expectedNfc, normalized);
        Assert.True(normalized.IsNormalized(NormalizationForm.FormC));
    }

    [Fact]
    public void ScribanUniversalFunctions_Should_Compute_Decimal_Aggregations_And_ZeroGdi_Qr_Barcode_Svg()
    {
        var items = new List<IReadOnlyDictionary<string, object?>>
        {
            new Dictionary<string, object?> { ["cat"] = "A", ["amount"] = 100.10m },
            new Dictionary<string, object?> { ["cat"] = "A", ["amount"] = 200.20m },
            new Dictionary<string, object?> { ["cat"] = "B", ["amount"] = 50.00m },
        };

        Assert.Equal(350.30m, ScribanUniversalFunctions.Sum(items, "amount"));
        Assert.Equal(50.00m, ScribanUniversalFunctions.Min(items, "amount"));
        Assert.Equal(200.20m, ScribanUniversalFunctions.Max(items, "amount"));
        Assert.Equal(3, ScribanUniversalFunctions.Count(items));
        Assert.Equal(2, ScribanUniversalFunctions.GroupBy(items, "cat").Count);

        var qrUri = ScribanUniversalFunctions.QrCode("https://smkdoc.internal/verify/INV-001", 128);
        Assert.StartsWith("data:image/svg+xml;base64,", qrUri, StringComparison.Ordinal);

        var barcodeUri = ScribanUniversalFunctions.Barcode("INV-2026-0001", "CODE_128", 240, 64);
        Assert.StartsWith("data:image/svg+xml;base64,", barcodeUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DataBindingEngine_Should_Reject_Missing_Required_With_Pointer_And_Coalesce_Optional_Default()
    {
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<HybridCache>();

        var engine = new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), cache);
        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["customer"],
              "properties": {
                "customer": {
                  "type": "object",
                  "required": ["taxId"],
                  "properties": {
                    "taxId": { "type": "string" },
                    "branch": { "type": "string", "default": "สำนักงานใหญ่" }
                  }
                }
              }
            }
            """;

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => engine.BindAsync(
            new DataBindingInput
            {
                TenantId = Guid.CreateVersion7(),
                VariablesUtf8 = """{"customer":{}}"""u8.ToArray(),
                VariableSchemaJson = schema,
                IsPreviewMode = false,
            },
            CancellationToken.None));

        Assert.Equal(ErrorCodes.SchemaValidationFailed, ex.ErrorCode);
        Assert.Contains(ex.Errors, e => e.JsonPointer.StartsWith("/variables", StringComparison.Ordinal));

        var bound = await engine.BindAsync(
            new DataBindingInput
            {
                TenantId = Guid.CreateVersion7(),
                VariablesUtf8 = """{"customer":{"taxId":"0105555000001"}}"""u8.ToArray(),
                VariableSchemaJson = schema,
                IsPreviewMode = false,
            },
            CancellationToken.None);

        var customer = Assert.IsType<Dictionary<string, object?>>(bound.RootVariables["customer"]);
        Assert.Equal("สำนักงานใหญ่", customer["branch"]);
    }

    [Fact]
    public async Task HtmlRenderEngine_Should_Throw_UndefinedVariableInPreview_When_StrictVariables_Enabled()
    {
        var htmlEngine = new HtmlRenderEngine();
        await using var template = new MemoryStream("<p>{{ missing_typo }}</p>"u8.ToArray());
        await using var output = new MemoryStream();

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => htmlEngine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = template,
                BoundData = new BoundDataContext
                {
                    RootVariables = new Dictionary<string, object?>(),
                    Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(),
                    StrictVariables = true,
                },
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Html,
                TenantFonts = [],
            },
            output,
            CancellationToken.None));

        Assert.Equal(ErrorCodes.UndefinedVariableInPreview, ex.ErrorCode);
    }

    [Fact]
    public async Task DataBindingEngine_PreviewMode_Should_Still_Apply_Schema_Defaults()
    {
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<HybridCache>();

        var engine = new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), cache);
        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["taxId"],
              "properties": {
                "taxId": { "type": "string" },
                "branch": { "type": "string", "default": "สำนักงานใหญ่" }
              }
            }
            """;

        var bound = await engine.BindAsync(
            new DataBindingInput
            {
                TenantId = Guid.CreateVersion7(),
                VariablesUtf8 = "{}"u8.ToArray(),
                VariableSchemaJson = schema,
                IsPreviewMode = true,
            },
            CancellationToken.None);

        Assert.True(bound.StrictVariables);
        Assert.Equal("สำนักงานใหญ่", bound.RootVariables["branch"]);
    }

    [Fact]
    public async Task DataBindingEngine_Should_Respect_Dataset_CacheTtlSeconds_Zero_And_NonZero()
    {
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<HybridCache>();

        var tenantId = Guid.CreateVersion7();
        var port = Substitute.For<IDatasetExecutionPort>();
        port.FindDescriptorByAliasAsync(tenantId, "live_ds", Arg.Any<CancellationToken>())
            .Returns(new DatasetCacheDescriptor(Guid.CreateVersion7(), Version: 1, CacheTtlSeconds: 0));
        port.FindDescriptorByAliasAsync(tenantId, "cached_ds", Arg.Any<CancellationToken>())
            .Returns(new DatasetCacheDescriptor(Guid.CreateVersion7(), Version: 1, CacheTtlSeconds: 60));

        IReadOnlyList<IReadOnlyDictionary<string, object?>> sampleRows = [new Dictionary<string, object?> { ["v"] = 1 }];
        port.ExecuteByAliasAsync(tenantId, Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>())
            .Returns(new DatasetExecutionResult(sampleRows));

        var engine = new DataBindingEngine(port, cache);
        var input = new DataBindingInput
        {
            TenantId = tenantId,
            VariablesUtf8 = "{}"u8.ToArray(),
            DatasetBindings =
            [
                new DatasetBindingDto { Alias = "live_ds" },
                new DatasetBindingDto { Alias = "cached_ds" },
            ],
            IsPreviewMode = false,
        };

        await engine.BindAsync(input, CancellationToken.None);
        await engine.BindAsync(input, CancellationToken.None);

        await port.Received(2).ExecuteByAliasAsync(tenantId, "live_ds", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>());
        await port.Received(1).ExecuteByAliasAsync(tenantId, "cached_ds", Arg.Any<IReadOnlyDictionary<string, object?>>(), Arg.Any<CancellationToken>());
    }
}
