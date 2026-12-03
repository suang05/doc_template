using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record DatasetBindingDto
{
    public required string Alias { get; init; }

    public IReadOnlyDictionary<string, string>? ParameterMap { get; init; }
}
