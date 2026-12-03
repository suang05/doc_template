using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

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
