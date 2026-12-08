using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Rendering;

public sealed class DocumentVersion : Entity<Guid>, IMustHaveTenant
{
    private DocumentVersion()
    {
        StorageKey = string.Empty;
        Sha256Hex = null!;
    }

    public TenantId TenantId { get; private set; }

    public DocumentId DocumentId { get; private set; }

    public int VersionNumber { get; private set; }

    public int TemplateVersionNumber { get; private set; }

    public OutputFormat OutputFormat { get; private set; }

    public string StorageKey { get; private set; }

    public long FileSizeBytes { get; private set; }

    public Sha256Hash Sha256Hex { get; private set; }

    internal static DocumentVersion Create(
        TenantId tenantId,
        DocumentId documentId,
        int versionNumber,
        DocumentVersionInput input,
        DateTimeOffset now)
    {
        if (versionNumber < 1)
        {
            throw DomainValidationException.InvalidFormat(nameof(versionNumber), "Version number must be >= 1.");
        }

        if (input.TemplateVersionNumber < 1)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.TemplateVersionNumber), "Template version number must be >= 1.");
        }

        if (input.OutputFormat == OutputFormat.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.OutputFormat), "Output format is required.");
        }

        if (string.IsNullOrWhiteSpace(input.StorageKey))
        {
            throw DomainValidationException.Required(nameof(input.StorageKey));
        }

        if (input.FileSizeBytes < 0)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.FileSizeBytes), "File size cannot be negative.");
        }

        var entity = new DocumentVersion
        {
            Id = input.VersionId is { } vid && vid != Guid.Empty ? vid : Guid.CreateVersion7(),
            TenantId = tenantId,
            DocumentId = documentId,
            VersionNumber = versionNumber,
            TemplateVersionNumber = input.TemplateVersionNumber,
            OutputFormat = input.OutputFormat,
            StorageKey = input.StorageKey.Trim(),
            FileSizeBytes = input.FileSizeBytes,
            Sha256Hex = input.Sha256,
        };
        entity.SetCreated(now);
        return entity;
    }
}
