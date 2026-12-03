using System.Diagnostics;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public static class RenderingMappings
{
    public static DocumentDto ToDto(this Document entity) =>
        new()
        {
            Id = entity.Id.Value,
            DocumentRef = entity.DocumentRef,
            TemplateId = entity.TemplateId,
            LatestVersionNumber = entity.LatestVersionNumber,
            Versions = [.. entity.Versions.OrderByDescending(v => v.VersionNumber).Select(ToDto)],
            Version = entity.Version,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
        };

    public static DocumentVersionDto ToDto(this DocumentVersion version) =>
        new()
        {
            Id = version.Id,
            VersionNumber = version.VersionNumber,
            TemplateVersionNumber = version.TemplateVersionNumber,
            OutputFormat = version.OutputFormat.ToString(),
            FileSizeBytes = version.FileSizeBytes,
            Sha256Hex = version.Sha256Hex.Value,
            CreatedAt = version.CreatedAt,
        };

    public static GenerateDocumentDto ToGenerateDto(this Document document, DocumentVersion version, int renderDurationMs) =>
        new()
        {
            Id = document.Id.Value,
            DocumentRef = document.DocumentRef,
            VersionNumber = version.VersionNumber,
            OutputFormat = version.OutputFormat.ToString(),
            FileSizeBytes = version.FileSizeBytes,
            Sha256Hex = version.Sha256Hex.Value,
            RenderDurationMs = renderDurationMs,
            DownloadUrl = $"/api/v1/documents/{document.Id.Value:D}/download?version={version.VersionNumber}",
            Version = document.Version,
            CreatedAt = version.CreatedAt,
        };

    public static DocumentJobStatusDto ToStatusDto(this DocumentJob job) =>
        new()
        {
            Id = job.Id.Value,
            Status = job.Status.ToString(),
            TotalCount = job.TotalCount,
            SucceededCount = job.SucceededCount,
            FailedCount = job.FailedCount,
            CancelRequested = job.CancelRequested,
            Version = job.Version,
            CreatedAt = job.CreatedAt,
            CompletedAt = job.CompletedAt,
        };

    public static OutputFormat ParseOutputFormat(string raw)
    {
        if (Enum.TryParse<OutputFormat>(raw, ignoreCase: true, out var format) && format != OutputFormat.None)
        {
            return format;
        }

        throw new DomainValidationException($"Unsupported output format '{raw}'.", ErrorCodes.UnsupportedFormat);
    }

    public static void EnsureConversionSupported(string templateFormat, OutputFormat outputFormat)
    {
        var supported = (templateFormat.ToUpperInvariant(), outputFormat) switch
        {
            ("HTML", OutputFormat.Pdf or OutputFormat.Html) => true,
            ("DOCX", OutputFormat.Docx or OutputFormat.Pdf) => true,
            ("XLSX", OutputFormat.Xlsx or OutputFormat.Pdf or OutputFormat.Csv) => true,
            _ => false,
        };

        if (!supported)
        {
            throw new DomainValidationException(
                $"Cannot render template format '{templateFormat}' as '{outputFormat}'.",
                ErrorCodes.UnsupportedFormat);
        }
    }

    public static (string ContentType, string Extension) GetFormatMetadata(OutputFormat outputFormat) =>
        outputFormat switch
        {
            OutputFormat.Pdf => ("application/pdf", "pdf"),
            OutputFormat.Docx => ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx"),
            OutputFormat.Xlsx => ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx"),
            OutputFormat.Csv => ("text/csv; charset=utf-8", "csv"),
            OutputFormat.Html => ("text/html; charset=utf-8", "html"),
            _ => throw new UnreachableException($"Unsupported output format '{outputFormat}'."),
        };
}
