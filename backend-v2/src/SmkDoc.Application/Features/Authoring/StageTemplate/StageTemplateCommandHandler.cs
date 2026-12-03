using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.StageTemplate;

public sealed class StageTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateAssetIngestor assetIngestor) : IRequestHandler<StageTemplateCommand, StagedTemplateDto>
{
    public async Task<StagedTemplateDto> Handle(StageTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var record = await assetIngestor.StageAndUploadAsync(
            tenantId.Value,
            request.FileName,
            request.FileContent,
            cancellationToken);

        return record.ToDto();
    }
}
