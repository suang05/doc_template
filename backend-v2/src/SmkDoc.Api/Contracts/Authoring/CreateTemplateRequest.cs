using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed class CreateTemplateRequest
{
    [Required]
    public string Slug { get; init; } = string.Empty;

    [Required]
    public string Name { get; init; } = string.Empty;

    public string? Category { get; init; }

    public string? VariableSchemaJson { get; init; }

    [Required]
    public IFormFile File { get; init; } = null!;
}
