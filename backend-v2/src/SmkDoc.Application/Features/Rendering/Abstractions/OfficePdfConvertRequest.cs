namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record OfficePdfConvertRequest
{
    public required Stream OfficeDocumentStream { get; init; }

    public required string SourceFileName { get; init; }
}
