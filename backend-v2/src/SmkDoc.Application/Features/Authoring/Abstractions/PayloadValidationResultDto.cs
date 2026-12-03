using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record PayloadValidationResultDto
{
    public required bool Valid { get; init; }

    public required IReadOnlyList<ErrorDetailItem> Errors { get; init; }
}
