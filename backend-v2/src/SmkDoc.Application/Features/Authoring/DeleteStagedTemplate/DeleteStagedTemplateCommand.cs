using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.DeleteStagedTemplate;

public sealed record DeleteStagedTemplateCommand(Guid StagedId) : IRequest<Unit>;

public sealed class DeleteStagedTemplateCommandHandler(
    ITenantContext tenantContext,
    IStagedTemplateStore stagedStore,
    IStoragePort storagePort) : IRequestHandler<DeleteStagedTemplateCommand, Unit>
{
    public async Task<Unit> Handle(DeleteStagedTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var record = await stagedStore.GetAsync(tenantId.Value, request.StagedId, cancellationToken);
        if (record is not null)
        {
            await stagedStore.DeleteAsync(tenantId.Value, request.StagedId, cancellationToken);
            try
            {
                await storagePort.DeleteAsync(record.TempStorageKey, CancellationToken.None);
            }
            catch (ExternalServiceException)
            {
                // Best-effort cleanup of temp staged object.
            }
        }

        return Unit.Value;
    }
}
