using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Integration;

public sealed class DataConnection : AggregateRoot<DataConnectionId>, IMustHaveTenant
{
    private DataConnection()
    {
    }

    public TenantId TenantId { get; private init; }

    public string Name { get; private set; } = string.Empty;

    public DatabaseProvider Provider { get; private set; }

    public string EncryptedConnectionString { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public static DataConnection Create(
        TenantId tenantId,
        string name,
        DatabaseProvider provider,
        string encryptedConnectionString,
        DateTimeOffset now)
    {
        if (provider == DatabaseProvider.None)
        {
            throw DomainValidationException.Required(nameof(DatabaseProvider));
        }

        var connection = new DataConnection
        {
            Id = DataConnectionId.New(),
            TenantId = tenantId,
            Name = Guard.NotNullOrWhiteSpace(name, 120),
            Provider = provider,
            EncryptedConnectionString = Guard.NotNullOrWhiteSpace(encryptedConnectionString, 4000),
            IsActive = true,
        };
        connection.InitializeRoot(now);
        return connection;
    }

    public void Update(DataConnectionUpdateInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        EnsureVersionMatches(input.ExpectedVersion);

        if (input.Provider == DatabaseProvider.None)
        {
            throw DomainValidationException.Required(nameof(DatabaseProvider));
        }

        if (input.Provider != Provider && string.IsNullOrWhiteSpace(input.EncryptedConnectionString))
        {
            throw DomainValidationException.Required(nameof(input.EncryptedConnectionString));
        }

        Name = Guard.NotNullOrWhiteSpace(input.Name, 120);
        Provider = input.Provider;
        if (!string.IsNullOrWhiteSpace(input.EncryptedConnectionString))
        {
            EncryptedConnectionString = Guard.NotNullOrWhiteSpace(input.EncryptedConnectionString, 4000);
        }

        if (input.IsActive is { } active)
        {
            IsActive = active;
        }

        SetUpdated(now);
    }
}
