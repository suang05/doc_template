using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.Abstractions;

public static class IntegrationMappings
{
    public static DataConnectionDto ToDto(this DataConnection connection) =>
        new()
        {
            Id = connection.Id.Value,
            Name = connection.Name,
            Provider = connection.Provider.ToString(),
            IsActive = connection.IsActive,
            HasCredentialsConfigured = !string.IsNullOrWhiteSpace(connection.EncryptedConnectionString),
            Version = connection.Version,
            CreatedAt = connection.CreatedAt,
            UpdatedAt = connection.UpdatedAt,
        };

    public static DatasetDto ToDto(this Dataset dataset) =>
        new()
        {
            Id = dataset.Id.Value,
            DataConnectionId = dataset.DataConnectionId.Value,
            Alias = dataset.Alias.Value,
            Name = dataset.Name,
            SqlQueryTemplate = dataset.SqlQueryTemplate,
            ParameterSchema = dataset.ParameterSchema,
            CacheTtlSeconds = dataset.CacheTtlSeconds,
            Version = dataset.Version,
            CreatedAt = dataset.CreatedAt,
            UpdatedAt = dataset.UpdatedAt,
        };
}
