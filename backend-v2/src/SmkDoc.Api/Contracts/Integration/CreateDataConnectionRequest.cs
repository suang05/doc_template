using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Api.Contracts.Integration;

public sealed record CreateDataConnectionRequest
{
    [Required]
    public required string Name { get; init; }

    [Required]
    public required string Provider { get; init; }

    [Required]
    public required string ConnectionString { get; init; }
}
