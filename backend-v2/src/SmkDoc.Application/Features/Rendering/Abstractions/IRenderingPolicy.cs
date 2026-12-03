using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IRenderingPolicy
{
    TenantId CurrentTenantId { get; }

    string CallerIdentity { get; }

    DateTimeOffset UtcNow { get; }

    Task<PublishedTemplateManifest> ResolveActiveTemplateAsync(
        string slug,
        int? explicitVersion,
        CancellationToken ct);

    Task<PublishedTemplateManifest> ResolveTemplateVersionByIdAsync(
        Guid templateId,
        int versionNumber,
        CancellationToken ct);

    Task EnsureMonthlyQuotaAsync(int currentMonthCount, CancellationToken ct);

    Task EnsureBatchQuotaAsync(int itemCount, CancellationToken ct);

    void SetIdempotencyResponse<T>(T response);
}
