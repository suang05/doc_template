using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;

namespace SmkDoc.Tests.Common.Builders;

internal sealed class TemplateBuilder
{
    private TenantId _tenantId = TenantId.New();
    private string _slug = "invoice-monthly";
    private string _name = "Monthly Invoice";
    private string? _category = "billing";
    private TemplateFormat _format = TemplateFormat.Html;
    private string _storageKey = "tenants/t1/templates/tpl1/v1.html";
    private string _sha256 = new('a', 64);
    private string _variableSchemaJson = """{"type":"object","properties":{"customer":{"type":"object","properties":{"name":{"type":"string"}}}}}""";
    private IReadOnlyList<DatasetBinding>? _datasetBindings;
    private DateTimeOffset _now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public TemplateBuilder WithTenantId(TenantId tenantId)
    {
        _tenantId = tenantId;
        return this;
    }

    public TemplateBuilder WithSlug(string slug)
    {
        _slug = slug;
        return this;
    }

    public TemplateBuilder WithName(string name)
    {
        _name = name;
        return this;
    }

    public TemplateBuilder WithFormat(TemplateFormat format)
    {
        _format = format;
        return this;
    }

    public TemplateBuilder WithVariableSchema(string json)
    {
        _variableSchemaJson = json;
        return this;
    }

    public TemplateBuilder WithDatasetBindings(IReadOnlyList<DatasetBinding> bindings)
    {
        _datasetBindings = bindings;
        return this;
    }

    public TemplateBuilder At(DateTimeOffset now)
    {
        _now = now;
        return this;
    }

    public Template Build() =>
        Template.CreateWithId(
            TemplateId.New(),
            new TemplateCreationInput
            {
                TenantId = _tenantId,
                Slug = TemplateSlug.Create(_slug),
                Name = _name,
                Category = _category,
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = _format,
                    StorageKey = _storageKey,
                    Sha256 = Sha256Hash.Create(_sha256),
                    VariableSchemaJson = _variableSchemaJson,
                    DatasetBindings = _datasetBindings,
                },
            },
            _now);
}
