using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Tests.Common.Builders;

public sealed class DocumentJobBuilder
{
    private TenantId _tenantId = TenantId.New();
    private Guid _templateId = Guid.CreateVersion7();
    private OutputFormat _outputFormat = OutputFormat.Pdf;
    private bool _bundleAsZip = true;
    private DateTimeOffset _now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private List<DocumentJobItemSpec> _items =
    [
        new() { ItemIndex = 0, DocumentRef = "RPT-0001", VariablesJson = """{"name":"Alice"}""" },
        new() { ItemIndex = 1, DocumentRef = "RPT-0002", VariablesJson = """{"name":"Bob"}""" },
    ];

    public DocumentJobBuilder ForTenant(TenantId tenantId)
    {
        _tenantId = tenantId;
        return this;
    }

    public DocumentJobBuilder WithTemplate(Guid templateId)
    {
        _templateId = templateId;
        return this;
    }

    public DocumentJobBuilder WithOutputFormat(OutputFormat format)
    {
        _outputFormat = format;
        return this;
    }

    public DocumentJobBuilder WithBundleAsZip(bool bundle)
    {
        _bundleAsZip = bundle;
        return this;
    }

    public DocumentJobBuilder WithItems(params DocumentJobItemSpec[] specs)
    {
        _items = [.. specs];
        return this;
    }

    public DocumentJobBuilder At(DateTimeOffset now)
    {
        _now = now;
        return this;
    }

    public DocumentJob Build() =>
        DocumentJob.Create(
            new DocumentJobCreationInput
            {
                TenantId = _tenantId,
                TemplateId = _templateId,
                TemplateVersionNumber = 1,
                OutputFormat = _outputFormat,
                BundleAsZip = _bundleAsZip,
                Items = _items,
            },
            _now);
}
