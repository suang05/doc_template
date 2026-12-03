using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed class UploadFontRequest
{
    [Required]
    public string Slug { get; init; } = string.Empty;

    [Required]
    public string FamilyName { get; init; } = string.Empty;

    [Range(100, 900)]
    public int Weight { get; init; } = 400;

    [Required]
    public string Style { get; init; } = "normal";

    [Required]
    public IFormFile File { get; init; } = null!;
}
