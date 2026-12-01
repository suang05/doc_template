namespace SmkDoc.Migrator;

public interface ISuperAdminBootstrapRunner
{
    Task SeedIfEmptyAsync(CancellationToken ct);
}
