using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentCreationInput
{
    public required TenantId TenantId { get; init; }

    public required string DocumentRef { get; init; }

    public required Guid TemplateId { get; init; }

    public required DocumentVersionInput InitialVersion { get; init; }
}
