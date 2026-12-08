using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record SynthesisUploadInput
{
    public required Guid TenantId { get; init; }

    public required Guid DocumentId { get; init; }

    public required Guid DocumentVersionId { get; init; }

    public required PublishedTemplateManifest Manifest { get; init; }

    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }

    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }

    public required DateTimeOffset Timestamp { get; init; }
}
