using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Authoring;

public sealed record TemplateCreationInput
{
    public required TenantId TenantId { get; init; }

    public required TemplateSlug Slug { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public required TemplateVersionCreationInput InitialVersion { get; init; }
}
