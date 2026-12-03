using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Tests.Common.Builders;

public sealed class DocumentBuilder
{
    private TenantId _tenantId = TenantId.New();
    private string _documentRef = "INV-2026-0001";
    private Guid _templateId = Guid.CreateVersion7();
    private OutputFormat _outputFormat = OutputFormat.Pdf;
    private DateTimeOffset _now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    public DocumentBuilder ForTenant(TenantId tenantId)
    {
        _tenantId = tenantId;
        return this;
    }

    public DocumentBuilder WithRef(string documentRef)
    {
        _documentRef = documentRef;
        return this;
    }

    public DocumentBuilder WithTemplate(Guid templateId)
    {
        _templateId = templateId;
        return this;
    }

    public DocumentBuilder WithFormat(OutputFormat format)
    {
        _outputFormat = format;
        return this;
    }

    public DocumentBuilder At(DateTimeOffset now)
    {
        _now = now;
        return this;
    }

    public Document Build() =>
        Document.CreateWithId(
            DocumentId.New(),
            new DocumentCreationInput
            {
                TenantId = _tenantId,
                DocumentRef = _documentRef,
                TemplateId = _templateId,
                InitialVersion = new DocumentVersionInput
                {
                    TemplateVersionNumber = 1,
                    OutputFormat = _outputFormat,
                    StorageKey = $"tenants/{_tenantId.Value:D}/documents/2026/12/doc.pdf",
                    FileSizeBytes = 1024,
                    Sha256 = Sha256Hash.Create(new string('a', 64)),
                },
            },
            _now);
}
