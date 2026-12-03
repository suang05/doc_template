using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface ITemplateAuthoringPolicy
{
    Task EnsureTemplateQuotaAvailableAsync(Guid tenantId, int activeTemplateCount, CancellationToken ct);

    Task<IReadOnlyList<DatasetBinding>?> ParseAndVerifyBindingsAsync(
        IReadOnlyList<DatasetBindingDto>? bindings,
        CancellationToken ct);
}
