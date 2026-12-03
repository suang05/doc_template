using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.GetStagedTemplate;

public sealed record GetStagedTemplateQuery(Guid StagedId) : IRequest<StagedTemplateDto>;

public sealed class GetStagedTemplateQueryHandler(
    ITenantContext tenantContext,
    IStagedTemplateStore stagedStore) : IRequestHandler<GetStagedTemplateQuery, StagedTemplateDto>
{
    public async Task<StagedTemplateDto> Handle(GetStagedTemplateQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var record = await stagedStore.GetAsync(tenantId.Value, request.StagedId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Staged template '{request.StagedId}' was not found or has expired.");

        return record.ToDto();
    }
}
