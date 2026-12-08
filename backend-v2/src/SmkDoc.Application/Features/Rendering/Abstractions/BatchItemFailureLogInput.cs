using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BatchItemFailureLogInput
{
    public required DocumentJob Job { get; init; }

    public required DocumentJobItem Item { get; init; }

    public required PublishedTemplateManifest Manifest { get; init; }

    public required string ErrorCode { get; init; }

    public required int RenderDurationMs { get; init; }
}
