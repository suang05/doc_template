using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Observability;
using SmkDoc.Infrastructure.Storage;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class DocumentSynthesizer(
    IDataBindingEngine dataBindingEngine,
    IRenderEngineFactory renderEngineFactory,
    IPdfRenderer pdfRenderer,
    IStoragePort storagePort,
    IFontCatalogReader fontCatalogReader) : IDocumentSynthesizer
{
    private const int CopyBufferSize = 65_536;

    public async Task<SynthesizedArtifact> SynthesizeAndUploadAsync(SynthesisUploadInput input, CancellationToken ct)
    {
        RenderingMappings.EnsureConversionSupported(input.Manifest.Format, input.OutputFormat);
        using var activity = PlatformTelemetry.ActivitySource.StartActivity("DocumentSynthesizer.SynthesizeAndUpload");
        activity?.SetTag("tenant.id", input.TenantId.ToString("D"));
        activity?.SetTag("template.slug", input.Manifest.Slug);
        activity?.SetTag("output.format", input.OutputFormat.ToString());
        var sw = Stopwatch.StartNew();

        var effectiveProfile = MergeRenderProfile(input.Manifest.RenderProfile, input.RenderProfileOverride);
        var boundData = await dataBindingEngine.BindAsync(
            new DataBindingInput
            {
                TenantId = input.TenantId,
                VariablesUtf8 = input.VariablesUtf8,
                DatasetParamsUtf8 = input.DatasetParamsUtf8,
                VariableSchemaJson = input.Manifest.VariableSchemaJson,
                DatasetBindings = input.Manifest.DatasetBindings,
                IsPreviewMode = false,
            },
            ct);

        var tenantFonts = await fontCatalogReader.ListTenantFontsAsync(input.TenantId, ct);
        await using var templateStream = await storagePort.DownloadAsync(input.Manifest.StorageKey, ct);
        var stageRequest = new StageRenderSpec(
            templateStream, input.Manifest.Format, boundData, effectiveProfile, input.OutputFormat, tenantFonts);
        await using var outputSpool = await RenderToSpoolAsync(stageRequest, ct);

        var (contentType, ext) = RenderingMappings.GetFormatMetadata(input.OutputFormat);
        var storageKey = StorageObjectKeys.RenderedDocument(
            input.TenantId,
            input.Timestamp,
            input.DocumentId,
            input.DocumentVersionId,
            ext);
        await storagePort.UploadAsync(storageKey, outputSpool, contentType, ct);

        var durationMs = (int)sw.ElapsedMilliseconds;
        PlatformTelemetry.DocumentRenderDurationMs.Record(durationMs);
        PlatformTelemetry.DocumentRenderCount.Add(1);

        return new SynthesizedArtifact
        {
            StorageKey = storageKey,
            FileSizeBytes = outputSpool.Length,
            Sha256Hex = outputSpool.Sha256Hex,
            RenderDurationMs = durationMs,
        };
    }

    public async Task<BinaryStreamDto> RenderPreviewStreamAsync(PreviewRenderInput input, CancellationToken ct)
    {
        var templateFormat = input.Manifest?.Format ?? input.InlineTemplateFormat ?? "Html";
        RenderingMappings.EnsureConversionSupported(templateFormat, input.OutputFormat);

        var baseProfile = input.Manifest?.RenderProfile ?? new RenderProfileDto();
        var effectiveProfile = MergeRenderProfile(baseProfile, input.RenderProfileOverride);
        var boundData = await dataBindingEngine.BindAsync(
            new DataBindingInput
            {
                TenantId = input.TenantId,
                VariablesUtf8 = input.VariablesUtf8,
                DatasetParamsUtf8 = input.DatasetParamsUtf8,
                VariableSchemaJson = input.Manifest?.VariableSchemaJson,
                DatasetBindings = input.Manifest?.DatasetBindings,
                IsPreviewMode = true,
            },
            ct);

        var tenantFonts = await fontCatalogReader.ListTenantFontsAsync(input.TenantId, ct);
        await using var templateStream = input.Manifest is not null
            ? await storagePort.DownloadAsync(input.Manifest.StorageKey, ct)
            : new MemoryStream(Encoding.UTF8.GetBytes(input.InlineTemplateContent ?? string.Empty));

        var stageRequest = new StageRenderSpec(
            templateStream, templateFormat, boundData, effectiveProfile, input.OutputFormat, tenantFonts);
        var outputSpool = await RenderToSpoolAsync(stageRequest, ct);

        var (contentType, ext) = RenderingMappings.GetFormatMetadata(input.OutputFormat);
        return new BinaryStreamDto
        {
            Content = outputSpool,
            ContentType = contentType,
            FileName = $"preview.{ext}",
            Sha256Hex = outputSpool.Sha256Hex,
            FileSizeBytes = outputSpool.Length,
        };
    }

    public async Task<AuditPayloadPreparation> PrepareAuditPayloadAsync(
        Guid tenantId,
        Guid logId,
        ReadOnlyMemory<byte> payloadUtf8,
        DateTimeOffset timestamp,
        CancellationToken ct)
    {
        var effectiveBytes = payloadUtf8.IsEmpty ? "{}"u8.ToArray() : payloadUtf8;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(effectiveBytes.Span));
        var sizeBytes = effectiveBytes.Length;

        if (sizeBytes <= GenerationLog.InlinePayloadCutoffBytes)
        {
            return new AuditPayloadPreparation
            {
                PayloadSha256Hex = sha256,
                PayloadSizeBytes = sizeBytes,
                PayloadInlineJson = Encoding.UTF8.GetString(effectiveBytes.Span),
            };
        }

        var key = StorageObjectKeys.AuditPayload(tenantId, timestamp, logId);
        await using var gzipSpool = new HybridSpoolStream();
        await using (var gzip = new GZipStream(gzipSpool, CompressionLevel.Optimal, leaveOpen: true))
        {
            await gzip.WriteAsync(effectiveBytes, ct);
        }

        gzipSpool.Rewind();
        await storagePort.UploadAsync(key, gzipSpool, "application/gzip", ct);

        return new AuditPayloadPreparation
        {
            PayloadSha256Hex = sha256,
            PayloadSizeBytes = sizeBytes,
            PayloadStorageKey = key,
        };
    }

    public Task<BatchArchiveResult> PackageBatchArchiveAsync(BatchArchiveInput input, CancellationToken ct) =>
        BatchArchivePackager.PackageAsync(input, storagePort, ct);

    public async Task TryDeleteOrphanAsync(string storageKey, CancellationToken ct)
    {
        try
        {
            await storagePort.DeleteAsync(storageKey, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Activity.Current?.AddEvent(new ActivityEvent("orphan_cleanup_failed", tags: new ActivityTagsCollection
            {
                ["storage_key"] = storageKey,
                ["error"] = ex.GetType().Name,
            }));
        }
    }

    private async Task<HybridSpoolStream> RenderToSpoolAsync(StageRenderSpec spec, CancellationToken ct)
    {
        var engine = renderEngineFactory.GetEngine(spec.TemplateFormat);
        var stage1Spool = new HybridSpoolStream();
        try
        {
            await engine.RenderAsync(
                new RenderEngineInput
                {
                    TemplateStream = spec.TemplateStream,
                    BoundData = spec.BoundData,
                    EffectiveProfile = spec.Profile,
                    OutputFormat = spec.OutputFormat,
                    TenantFonts = spec.TenantFonts,
                },
                stage1Spool,
                ct);

            stage1Spool.Rewind();
            if (spec.OutputFormat != OutputFormat.Pdf)
            {
                await stage1Spool.ComputeSha256Async(ct);
                return stage1Spool;
            }

            var pdfSpool = await ConvertStage1ToPdfSpoolAsync(stage1Spool, spec, ct);
            await stage1Spool.DisposeAsync();
            await pdfSpool.ComputeSha256Async(ct);
            return pdfSpool;
        }
        catch
        {
            await stage1Spool.DisposeAsync();
            throw;
        }
    }

    private async Task<HybridSpoolStream> ConvertStage1ToPdfSpoolAsync(
        HybridSpoolStream stage1Spool,
        StageRenderSpec spec,
        CancellationToken ct)
    {
        await using var pdfStream = string.Equals(spec.TemplateFormat, "Html", StringComparison.OrdinalIgnoreCase)
            ? await pdfRenderer.RenderHtmlToPdfAsync(
                new HtmlPdfRenderRequest { HtmlStream = stage1Spool, Profile = spec.Profile, TenantFonts = spec.TenantFonts },
                ct)
            : await pdfRenderer.ConvertOfficeToPdfAsync(
                new OfficePdfConvertRequest
                {
                    OfficeDocumentStream = stage1Spool,
                    SourceFileName = $"document.{spec.TemplateFormat.ToLowerInvariant()}",
                },
                ct);

        var pdfSpool = new HybridSpoolStream();
        try
        {
            await pdfStream.CopyToAsync(pdfSpool, CopyBufferSize, ct);
            pdfSpool.Rewind();
            return pdfSpool;
        }
        catch
        {
            await pdfSpool.DisposeAsync();
            throw;
        }
    }

    private sealed record StageRenderSpec(
        Stream TemplateStream,
        string TemplateFormat,
        BoundDataContext BoundData,
        RenderProfileDto Profile,
        OutputFormat OutputFormat,
        IReadOnlyList<TenantFontAsset> TenantFonts);

    private static RenderProfileDto MergeRenderProfile(RenderProfileDto baseProfile, RenderProfileOverrideDto? over) =>
        over is null
            ? baseProfile
            : new RenderProfileDto
            {
                PageSize = over.PageSize ?? baseProfile.PageSize,
                Orientation = over.Orientation ?? baseProfile.Orientation,
                MarginTopMm = over.MarginTopMm ?? baseProfile.MarginTopMm,
                MarginRightMm = over.MarginRightMm ?? baseProfile.MarginRightMm,
                MarginBottomMm = over.MarginBottomMm ?? baseProfile.MarginBottomMm,
                MarginLeftMm = over.MarginLeftMm ?? baseProfile.MarginLeftMm,
                CustomWidthMm = over.CustomWidthMm ?? baseProfile.CustomWidthMm,
                CustomHeightMm = over.CustomHeightMm ?? baseProfile.CustomHeightMm,
                HeaderHtml = over.HeaderHtml ?? baseProfile.HeaderHtml,
                FooterHtml = over.FooterHtml ?? baseProfile.FooterHtml,
                DefaultLocale = over.DefaultLocale ?? baseProfile.DefaultLocale,
                DefaultTimeZone = over.DefaultTimeZone ?? baseProfile.DefaultTimeZone,
            };
}
