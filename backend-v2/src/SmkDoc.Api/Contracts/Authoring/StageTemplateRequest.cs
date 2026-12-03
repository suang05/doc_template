using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed class StageTemplateRequest
{
    [Required]
    public IFormFile File { get; init; } = null!;
}
