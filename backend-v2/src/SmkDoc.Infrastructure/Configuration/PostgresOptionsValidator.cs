using Microsoft.Extensions.Options;
using Npgsql;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class PostgresOptionsValidator : IValidateOptions<PostgresOptions>
{
    public ValidateOptionsResult Validate(string? name, PostgresOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.DefaultConnection)
            || string.IsNullOrWhiteSpace(options.MigratorConnection))
        {
            return ValidateOptionsResult.Success;
        }

        string? runtimeUser;
        string? migratorUser;
        try
        {
            runtimeUser = new NpgsqlConnectionStringBuilder(options.DefaultConnection).Username?.Trim();
            migratorUser = new NpgsqlConnectionStringBuilder(options.MigratorConnection).Username?.Trim();
        }
        catch (ArgumentException ex)
        {
            return ValidateOptionsResult.Fail($"Invalid PostgreSQL connection string: {ex.Message}");
        }

        if (!string.IsNullOrWhiteSpace(runtimeUser)
            && !string.IsNullOrWhiteSpace(migratorUser)
            && string.Equals(runtimeUser, migratorUser, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Fail(
                $"ConnectionStrings:DefaultConnection and ConnectionStrings:MigratorConnection must use distinct PostgreSQL roles (both specify '{runtimeUser}').");
        }

        return ValidateOptionsResult.Success;
    }
}
