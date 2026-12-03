using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Rendering;

public sealed class GenerationLog : Entity<GenerationLogId>, IMustHaveTenant
{
    public const int InlinePayloadCutoffBytes = 16_384;

    private GenerationLog()
    {
        TemplateSlug = string.Empty;
        CallerIdentity = string.Empty;
        PayloadSha256Hex = null!;
    }

    public TenantId TenantId { get; private set; }

    public Guid? DocumentId { get; private set; }

    public Guid? DocumentJobId { get; private set; }

    public string TemplateSlug { get; private set; }

    public int TemplateVersionNumber { get; private set; }

    public ExecutionPipeline Pipeline { get; private set; }

    public OutputFormat OutputFormat { get; private set; }

    public GenerationLogStatus Status { get; private set; }

    public string CallerIdentity { get; private set; }

    public Sha256Hash PayloadSha256Hex { get; private set; }

    public long PayloadSizeBytes { get; private set; }

    public string? PayloadInlineJson { get; private set; }

    public string? PayloadStorageKey { get; private set; }

    public int RenderDurationMs { get; private set; }

    public string? ErrorCode { get; private set; }

    public static GenerationLog Create(GenerationLogCreationInput input, DateTimeOffset now)
    {
        ValidatePayloadCutoff(input);

        var log = new GenerationLog
        {
            Id = input.Id,
            TenantId = input.TenantId,
            DocumentId = input.DocumentId,
            DocumentJobId = input.DocumentJobId,
            TemplateSlug = input.TemplateSlug.Trim(),
            TemplateVersionNumber = input.TemplateVersionNumber,
            Pipeline = input.Pipeline,
            OutputFormat = input.OutputFormat,
            Status = input.Status,
            CallerIdentity = string.IsNullOrWhiteSpace(input.CallerIdentity) ? "system" : input.CallerIdentity.Trim(),
            PayloadSha256Hex = input.PayloadSha256,
            PayloadSizeBytes = input.PayloadSizeBytes,
            PayloadInlineJson = input.PayloadInlineJson,
            PayloadStorageKey = input.PayloadStorageKey,
            RenderDurationMs = Math.Max(0, input.RenderDurationMs),
            ErrorCode = string.IsNullOrWhiteSpace(input.ErrorCode) ? null : input.ErrorCode.Trim(),
        };
        log.SetCreated(now);
        return log;
    }

    private static void ValidatePayloadCutoff(GenerationLogCreationInput input)
    {
        if (input.PayloadSizeBytes < 0)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.PayloadSizeBytes), "Payload size cannot be negative.");
        }

        if (input.PayloadSizeBytes <= InlinePayloadCutoffBytes)
        {
            if (string.IsNullOrWhiteSpace(input.PayloadInlineJson) || input.PayloadStorageKey is not null)
            {
                throw DomainValidationException.InvalidFormat(
                    nameof(input.PayloadInlineJson),
                    "Payloads <= 16 KB must store inline JSON with null storage key.");
            }

            return;
        }

        if (input.PayloadInlineJson is not null || string.IsNullOrWhiteSpace(input.PayloadStorageKey))
        {
            throw DomainValidationException.InvalidFormat(
                nameof(input.PayloadStorageKey),
                "Payloads > 16 KB must store a MinIO storage key with null inline JSON.");
        }
    }
}
