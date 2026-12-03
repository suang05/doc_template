namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IDatasetAliasLookup
{
    Task<IReadOnlySet<string>> GetExistingAliasesAsync(IReadOnlyCollection<string> aliases, CancellationToken ct);
}
