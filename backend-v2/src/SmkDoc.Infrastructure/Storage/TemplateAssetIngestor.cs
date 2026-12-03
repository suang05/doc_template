using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.Storage;

public sealed class TemplateAssetIngestor(
    IStoragePort storagePort,
    IStagedTemplateStore stagedStore,
    TimeProvider timeProvider,
    ILogger<TemplateAssetIngestor> logger) : ITemplateAssetIngestor
{
    private const long MaxTemplateBytes = 20L * 1024 * 1024;
    private static readonly TimeSpan StagedTtl = TimeSpan.FromMinutes(30);

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public async Task<StoredTemplateAsset> ScanHashAndUploadAsync(TemplateAssetUploadInput input, CancellationToken ct)
    {
        var (format, ext, contentType) = ResolveFormat(input.FileName, input.ExpectedFormat);
        await using var spool = new HybridSpoolStream();
        await spool.CopyFromAsync(input.FileContent, MaxTemplateBytes, ct);
        ScanSpoolSecurity(spool, format, input.FileName);

        var variables = TemplateVariableExtractor.ExtractVariables(spool, format);
        var suggestedSchema = TemplateVariableExtractor.BuildSuggestedSchemaJson(variables);
        var storageKey = StorageObjectKeys.TemplateSource(input.TenantId, input.TemplateId, input.VersionNumber, ext);

        spool.Rewind();
        await storagePort.UploadAsync(storageKey, spool, contentType, ct);

        return new StoredTemplateAsset
        {
            Format = format,
            FileExtension = ext,
            ContentType = contentType,
            StorageKey = storageKey,
            FileSizeBytes = spool.Length,
            Sha256Hex = spool.Sha256Hex,
            DiscoveredVariables = variables,
            SuggestedVariableSchemaJson = suggestedSchema,
            UploadedAt = timeProvider.GetUtcNow(),
        };
    }

    public async Task<StagedTemplateRecord> StageAndUploadAsync(
        Guid tenantId,
        string fileName,
        Stream source,
        CancellationToken ct)
    {
        var (format, ext, contentType) = ResolveFormat(fileName, expectedFormat: null);
        await using var spool = new HybridSpoolStream();
        await spool.CopyFromAsync(source, MaxTemplateBytes, ct);
        ScanSpoolSecurity(spool, format, fileName);

        var variables = TemplateVariableExtractor.ExtractVariables(spool, format);
        var suggestedSchema = TemplateVariableExtractor.BuildSuggestedSchemaJson(variables);
        var stagedId = Guid.CreateVersion7();
        var tempKey = StorageObjectKeys.StagedTemplateSource(tenantId, stagedId, ext);
        var now = timeProvider.GetUtcNow();

        spool.Rewind();
        await storagePort.UploadAsync(tempKey, spool, contentType, ct);

        var record = new StagedTemplateRecord
        {
            StagedId = stagedId,
            TenantId = tenantId,
            FileName = fileName.Trim(),
            Format = format.ToString(),
            FileExtension = ext,
            ContentType = contentType,
            TempStorageKey = tempKey,
            FileSizeBytes = spool.Length,
            Sha256Hex = spool.Sha256Hex,
            DiscoveredVariables = variables,
            SuggestedVariableSchema = suggestedSchema,
            CreatedAt = now,
            ExpiresAt = now.Add(StagedTtl),
        };

        try
        {
            await stagedStore.SaveAsync(record, ct);
            return record;
        }
        catch
        {
            await TryDeleteOrphanAsync(tempKey, CancellationToken.None);
            throw;
        }
    }

    public Task<StagedTemplateRecord?> GetStagedAsync(Guid tenantId, Guid stagedId, CancellationToken ct) =>
        stagedStore.GetAsync(tenantId, stagedId, ct);

    public async Task<string> PromoteStagedAsync(
        StagedTemplateRecord staged,
        Guid templateId,
        int versionNumber,
        CancellationToken ct)
    {
        var permanentKey = StorageObjectKeys.TemplateSource(staged.TenantId, templateId, versionNumber, staged.FileExtension);
        await using var sourceStream = await storagePort.DownloadAsync(staged.TempStorageKey, ct);
        await storagePort.UploadAsync(permanentKey, sourceStream, staged.ContentType, ct);
        return permanentKey;
    }

    public async Task TryCleanupStagedAsync(Guid tenantId, StagedTemplateRecord staged, CancellationToken ct)
    {
        try
        {
            await stagedStore.DeleteAsync(tenantId, staged.StagedId, ct);
        }
        catch (ExternalServiceException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, staged.StagedId.ToString(), ex);
        }

        await TryDeleteOrphanAsync(staged.TempStorageKey, CancellationToken.None);
    }

    public async Task TryDeleteOrphanAsync(string storageKey, CancellationToken ct)
    {
        try
        {
            await storagePort.DeleteAsync(storageKey, ct);
        }
        catch (OperationCanceledException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
        catch (IOException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
        catch (ExternalServiceException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
    }

    public async Task AuditStoredTemplateAsync(TemplatePublishAuditInput input, CancellationToken ct)
    {
        await using var templateStream = await storagePort.DownloadAsync(input.StorageKey, ct);
        var discovered = TemplateVariableExtractor.ExtractVariables(templateStream, input.Format);
        TemplateSchemaEvaluator.EnsureAllVariablesDeclared(discovered, input.VariableSchemaJson, input.DatasetBindings);
    }

    public Task<PayloadValidationResultDto> ValidatePayloadAsync(
        string variableSchemaJson,
        string payloadJson,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(TemplateSchemaEvaluator.ValidatePayload(variableSchemaJson, payloadJson));
    }

    private void ScanSpoolSecurity(Stream spool, TemplateFormat format, string fileName)
    {
        try
        {
            if (format is TemplateFormat.Docx or TemplateFormat.Xlsx)
            {
                ZipSecurityScanner.ValidateOpenXmlArchive(spool);
            }
            else
            {
                ValidateHtmlBytes(spool);
            }
        }
        catch (DomainValidationException ex)
        {
            SecurityLogEvents.TemplateSecurityRejected(logger, fileName, ex.Message);
            throw;
        }
    }

    private static (TemplateFormat Format, string Extension, string ContentType) ResolveFormat(
        string fileName,
        TemplateFormat? expectedFormat)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var detected = ext switch
        {
            "html" or "htm" => (TemplateFormat.Html, "html", "text/html; charset=utf-8"),
            "docx" => (TemplateFormat.Docx, "docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            "xlsx" => (TemplateFormat.Xlsx, "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            _ => throw new DomainValidationException(
                $"Unsupported template file extension '.{ext}'. Allowed: .html, .docx, .xlsx.",
                ErrorCodes.UnsupportedFormat),
        };

        if (expectedFormat is { } expected && expected != TemplateFormat.None && expected != detected.Item1)
        {
            throw new DomainValidationException(
                $"Uploaded file format '{detected.Item1}' does not match expected '{expected}'.",
                ErrorCodes.UnsupportedFormat);
        }

        return detected;
    }

    private static void ValidateHtmlBytes(Stream spool)
    {
        spool.Position = 0;
        Span<byte> probe = stackalloc byte[512];
        var read = spool.Read(probe);
        for (var i = 0; i < read; i++)
        {
            if (probe[i] == 0x00)
            {
                throw new DomainValidationException(
                    "Uploaded HTML template appears to contain binary NUL bytes.",
                    ErrorCodes.UnsupportedFormat);
            }
        }

        spool.Position = 0;
    }
}
