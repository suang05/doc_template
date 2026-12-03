using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IBatchJobProcessor
{
    Task<BatchItemOutcome> ProcessItemAsync(
        DocumentJob job,
        DocumentJobItem item,
        PublishedTemplateManifest manifest,
        CancellationToken ct);

    Task<BatchArchiveResult> PackageArchiveAsync(BatchArchiveInput input, CancellationToken ct);
}
