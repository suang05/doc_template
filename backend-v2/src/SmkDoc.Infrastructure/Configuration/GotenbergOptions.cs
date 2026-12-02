using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class GotenbergOptions
{
    public const string SectionName = "Gotenberg";

    [Required]
    [Url]
    public string BaseUrl { get; init; } = string.Empty;

    [Range(1, 32)]
    public int MaxConcurrentRenders { get; init; } = 4;

    [Range(5, 120)]
    public int TimeoutSeconds { get; init; } = 30;
}
