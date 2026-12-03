using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record TemplateAssetUploadInput
{
    public required Guid TenantId { get; init; }

    public required Guid TemplateId { get; init; }

    public required int VersionNumber { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }

    public TemplateFormat? ExpectedFormat { get; init; }
}
