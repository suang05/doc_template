using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace SmkDoc.Api.Contracts.Integration;

public sealed record CreateDatasetRequest
{
    [Required]
    public required Guid DataConnectionId { get; init; }

    [Required]
    public required string Alias { get; init; }

    [Required]
    public required string Name { get; init; }

    [Required]
    public required string SqlQueryTemplate { get; init; }

    public JsonElement? ParameterSchema { get; init; }

    [Range(0, 86_400)]
    public int CacheTtlSeconds { get; init; }
}
