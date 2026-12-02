namespace SmkDoc.Migrator;

public interface ISuperAdminBootstrapRunner
{
    Task SeedIfEmptyAsync(BootstrapOptions options, CancellationToken ct);
}
