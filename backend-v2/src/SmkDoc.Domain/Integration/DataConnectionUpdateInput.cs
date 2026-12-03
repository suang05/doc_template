namespace SmkDoc.Domain.Integration;

public sealed record DataConnectionUpdateInput
{
    public required string Name { get; init; }

    public required DatabaseProvider Provider { get; init; }

    public string? EncryptedConnectionString { get; init; }

    public bool? IsActive { get; init; }

    public required long ExpectedVersion { get; init; }
}
