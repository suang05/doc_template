using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Integration;

public sealed record UpdateDataConnectionRequest
{
    [Required]
    public required string Name { get; init; }

    [Required]
    public required string Provider { get; init; }

    public string? ConnectionString { get; init; }

    public bool? IsActive { get; init; }
}
