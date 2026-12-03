using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed class TemplateAuthoringPolicy(
    ITenantQuotaReader tenantQuotaReader,
    IDatasetAliasLookup datasetAliasLookup) : ITemplateAuthoringPolicy
{
    public async Task EnsureTemplateQuotaAvailableAsync(Guid tenantId, int activeTemplateCount, CancellationToken ct)
    {
        var quota = await tenantQuotaReader.GetQuotaAsync(tenantId, ct);
        var maxTemplates = quota?.MaxTemplatesPerTenant ?? 100;
        if (activeTemplateCount >= maxTemplates)
        {
            throw new ForbiddenException(
                $"Tenant template quota exceeded ({activeTemplateCount}/{maxTemplates}).",
                ErrorCodes.QuotaExceeded);
        }
    }

    public async Task<IReadOnlyList<DatasetBinding>?> ParseAndVerifyBindingsAsync(
        IReadOnlyList<DatasetBindingDto>? bindings,
        CancellationToken ct)
    {
        if (bindings is null)
        {
            return null;
        }

        var domainBindings = bindings
            .Select(b => DatasetBinding.Create(b.Alias, b.ParameterMap))
            .ToList();

        if (domainBindings.Count == 0)
        {
            return domainBindings;
        }

        var requestedAliases = domainBindings.Select(b => b.Alias).ToList();
        var existingAliases = await datasetAliasLookup.GetExistingAliasesAsync(requestedAliases, ct);
        var missing = requestedAliases.FirstOrDefault(a => !existingAliases.Contains(a));
        if (missing is not null)
        {
            throw DomainValidationException.InvalidFormat(nameof(bindings), $"Unknown dataset alias '{missing}'.");
        }

        return domainBindings;
    }
}
