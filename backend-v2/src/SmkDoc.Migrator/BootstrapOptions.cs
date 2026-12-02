using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Migrator;

public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";

    [Required]
    [EmailAddress]
    public string AdminEmail { get; init; } = string.Empty;

    [Required]
    [MinLength(12)]
    public string AdminPassword { get; init; } = string.Empty;

    [Required]
    public string AdminDisplayName { get; init; } = "System Administrator";
}
