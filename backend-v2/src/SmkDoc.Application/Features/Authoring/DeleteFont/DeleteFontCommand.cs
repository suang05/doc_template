using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.DeleteFont;

public sealed record DeleteFontCommand(Guid FontId) : IRequest<Unit>;

public sealed class DeleteFontCommandHandler(
    IFontRepository fontRepository,
    IFontAssetIngestor fontIngestor,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteFontCommand, Unit>
{
    public async Task<Unit> Handle(DeleteFontCommand request, CancellationToken cancellationToken)
    {
        var font = await fontRepository.FindByIdAsync((FontId)request.FontId, cancellationToken)
            ?? throw NotFoundException.For<Font>(request.FontId);

        var tenantId = font.TenantId.Value;
        var storageKey = font.StorageKey;

        fontRepository.Remove(font);
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateFontCatalogAsync(tenantId, cancellationToken);
        await fontIngestor.DeleteBestEffortAsync(storageKey, CancellationToken.None);
        return Unit.Value;
    }
}
