using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.DeleteStagedTemplate;

public sealed class DeleteStagedTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateAssetIngestor assetIngestor) : IRequestHandler<DeleteStagedTemplateCommand, Unit>
{
    public async Task<Unit> Handle(DeleteStagedTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var record = await assetIngestor.GetStagedAsync(tenantId.Value, request.StagedId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Staged template '{request.StagedId}' was not found or has expired.");

        await assetIngestor.TryCleanupStagedAsync(tenantId.Value, record, cancellationToken);
        return Unit.Value;
    }
}
