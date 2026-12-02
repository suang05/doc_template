using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class PostgresOptions
{
    public const string SectionName = "ConnectionStrings";

    [Required]
    public string DefaultConnection { get; init; } = string.Empty;

    public string? MigratorConnection { get; init; }
}
