using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.UploadFont;

public sealed class UploadFontCommandHandler(
    ITenantContext tenantContext,
    IFontRepository fontRepository,
    IFontAssetIngestor fontIngestor,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork) : IRequestHandler<UploadFontCommand, FontDto>
{
    public async Task<FontDto> Handle(UploadFontCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var slug = FontSlug.Create(request.Slug);
        if (await fontRepository.ExistsBySlugAsync(slug, cancellationToken))
        {
            throw ConflictException.DuplicateSlug(slug.Value);
        }

        var normalizedStyle = request.Style.Trim().ToLowerInvariant();
        if (await fontRepository.ExistsByFaceAsync(request.FamilyName.Trim(), request.Weight, normalizedStyle, cancellationToken))
        {
            throw new ConflictException(
                $"A font face for '{request.FamilyName.Trim()}' (weight {request.Weight}, style '{normalizedStyle}') already exists.");
        }

        var stored = await fontIngestor.ValidateAndUploadAsync(
            tenantId.Value, slug.Value, request.FileName, request.FileContent, cancellationToken);

        return await CommitOrCompensateAsync(tenantId, slug, request, stored, cancellationToken);
    }

    private async Task<FontDto> CommitOrCompensateAsync(
        TenantId tenantId,
        FontSlug slug,
        UploadFontCommand request,
        StoredFontAsset stored,
        CancellationToken ct)
    {
        try
        {
            var font = Font.CreateWithId(
                (FontId)stored.FontId,
                new FontCreationInput
                {
                    TenantId = tenantId,
                    Slug = slug,
                    FileExt = stored.FileExtension,
                    FamilyName = request.FamilyName,
                    Weight = request.Weight,
                    Style = request.Style,
                    StorageKey = stored.StorageKey,
                    Sha256 = Sha256Hash.Create(stored.Sha256Hex),
                },
                stored.UploadedAt);

            fontRepository.Add(font);
            await unitOfWork.CommitAsync(ct);
            await cacheInvalidator.InvalidateFontCatalogAsync(tenantId.Value, ct);
            return font.ToDto();
        }
        catch
        {
            await fontIngestor.DeleteBestEffortAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
