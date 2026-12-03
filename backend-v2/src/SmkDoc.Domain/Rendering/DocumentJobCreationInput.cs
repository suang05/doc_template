using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentJobCreationInput
{
    public required TenantId TenantId { get; init; }

    public required Guid TemplateId { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public required bool BundleAsZip { get; init; }

    public required IReadOnlyList<DocumentJobItemSpec> Items { get; init; }
}
