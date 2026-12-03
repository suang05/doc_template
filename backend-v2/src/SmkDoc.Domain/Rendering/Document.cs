using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Rendering;

public sealed class Document : AggregateRoot<DocumentId>, IMustHaveTenant
{
    private readonly List<DocumentVersion> _versions = [];

    private Document()
    {
        DocumentRef = string.Empty;
    }

    public TenantId TenantId { get; private set; }

    public string DocumentRef { get; private set; }

    public Guid TemplateId { get; private set; }

    public int LatestVersionNumber { get; private set; }

    public IReadOnlyCollection<DocumentVersion> Versions => _versions.AsReadOnly();

    public static Document CreateWithId(DocumentId id, DocumentCreationInput input, DateTimeOffset now)
    {
        var trimmedRef = input.DocumentRef?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedRef))
        {
            throw DomainValidationException.Required(nameof(input.DocumentRef));
        }

        if (trimmedRef.Length > 150)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.DocumentRef), "Document reference must not exceed 150 characters.");
        }

        if (input.TemplateId == Guid.Empty)
        {
            throw DomainValidationException.Required(nameof(input.TemplateId));
        }

        var doc = new Document
        {
            Id = id,
            TenantId = input.TenantId,
            DocumentRef = trimmedRef,
            TemplateId = input.TemplateId,
            LatestVersionNumber = 1,
        };
        doc.InitializeRoot(now);

        var initial = DocumentVersion.Create(input.TenantId, id, 1, input.InitialVersion, now);
        doc._versions.Add(initial);
        doc.EmitGeneratedEvent(initial, now);
        return doc;
    }

    public DocumentVersion AppendRevision(DocumentVersionInput input, bool allowRevision, DateTimeOffset now)
    {
        if (!allowRevision)
        {
            throw ConflictException.DuplicateDocumentRef(DocumentRef);
        }

        var nextVersion = _versions.Count == 0 ? LatestVersionNumber + 1 : _versions.Max(v => v.VersionNumber) + 1;
        var version = DocumentVersion.Create(TenantId, Id, nextVersion, input, now);
        _versions.Add(version);
        LatestVersionNumber = nextVersion;
        SetUpdated(now);
        EmitGeneratedEvent(version, now);
        return version;
    }

    private void EmitGeneratedEvent(DocumentVersion version, DateTimeOffset now) =>
        AddDomainEvent(new DocumentGeneratedDomainEvent
        {
            DocumentId = Id.Value,
            TenantId = TenantId.Value,
            DocumentRef = DocumentRef,
            VersionNumber = version.VersionNumber,
            OutputFormat = version.OutputFormat.ToString(),
            FileSizeBytes = version.FileSizeBytes,
            Sha256Hex = version.Sha256Hex.Value,
            OccurredAt = now,
        });
}
