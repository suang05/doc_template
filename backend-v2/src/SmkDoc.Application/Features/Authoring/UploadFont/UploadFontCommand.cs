using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.UploadFont;

public sealed record UploadFontCommand : IRequest<FontDto>
{
    public required string Slug { get; init; }

    public required string FamilyName { get; init; }

    public required int Weight { get; init; }

    public required string Style { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }
}

public sealed class UploadFontCommandValidator : AbstractValidator<UploadFontCommand>
{
    public UploadFontCommandValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
        RuleFor(x => x.FamilyName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Weight).InclusiveBetween(100, 900).Must(w => w % 100 == 0)
            .WithMessage("Weight must be a multiple of 100 (100..900).");
        RuleFor(x => x.Style).Must(s =>
            string.Equals(s, "normal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "italic", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Style must be 'normal' or 'italic'.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}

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

        var stored = await fontIngestor.ValidateAndUploadAsync(
            tenantId.Value,
            slug.Value,
            request.FileName,
            request.FileContent,
            cancellationToken);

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
            await unitOfWork.CommitAsync(cancellationToken);
            await cacheInvalidator.InvalidateFontCatalogAsync(tenantId.Value, cancellationToken);
            return font.ToDto();
        }
        catch
        {
            await fontIngestor.DeleteBestEffortAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
