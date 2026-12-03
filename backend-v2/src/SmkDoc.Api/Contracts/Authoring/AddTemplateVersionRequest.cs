using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed class AddTemplateVersionRequest
{
    public string? VariableSchemaJson { get; init; }

    [Required]
    public IFormFile File { get; init; } = null!;
}
