using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class IntegrationReadModel(AppDbContext dbContext) : IIntegrationReadModel, IDatasetAliasLookup
{
    public async Task<PagedResult<DataConnectionDto>> ListConnectionsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = dbContext.DataConnections.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => EF.Functions.ILike(c.Name, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(c => new DataConnectionDto
            {
                Id = c.Id.Value,
                Name = c.Name,
                Provider = c.Provider.ToString(),
                IsActive = c.IsActive,
                HasCredentialsConfigured = !string.IsNullOrEmpty(c.EncryptedConnectionString),
                Version = c.Version,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<DataConnectionDto>(items, safePage, safeSize, totalCount);
    }

    public async Task<DataConnectionDto?> GetConnectionByIdAsync(Guid connectionId, CancellationToken ct)
    {
        var id = (DataConnectionId)connectionId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var dto = await dbContext.DataConnections
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new DataConnectionDto
            {
                Id = c.Id.Value,
                Name = c.Name,
                Provider = c.Provider.ToString(),
                IsActive = c.IsActive,
                HasCredentialsConfigured = !string.IsNullOrEmpty(c.EncryptedConnectionString),
                Version = c.Version,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
            })
            .SingleOrDefaultAsync(ct);

        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<PagedResult<DatasetDto>> ListDatasetsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = dbContext.Datasets.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(d => EF.Functions.ILike(d.Name, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(d => d.Name)
            .ThenBy(d => d.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(d => new DatasetDto
            {
                Id = d.Id.Value,
                DataConnectionId = d.DataConnectionId.Value,
                Alias = d.Alias.Value,
                Name = d.Name,
                SqlQueryTemplate = d.SqlQueryTemplate,
                ParameterSchema = d.ParameterSchema,
                CacheTtlSeconds = d.CacheTtlSeconds,
                Version = d.Version,
                CreatedAt = d.CreatedAt,
                UpdatedAt = d.UpdatedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<DatasetDto>(items, safePage, safeSize, totalCount);
    }

    public async Task<DatasetDto?> GetDatasetByIdAsync(Guid datasetId, CancellationToken ct)
    {
        var id = (DatasetId)datasetId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var dto = await dbContext.Datasets
            .AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new DatasetDto
            {
                Id = d.Id.Value,
                DataConnectionId = d.DataConnectionId.Value,
                Alias = d.Alias.Value,
                Name = d.Name,
                SqlQueryTemplate = d.SqlQueryTemplate,
                ParameterSchema = d.ParameterSchema,
                CacheTtlSeconds = d.CacheTtlSeconds,
                Version = d.Version,
                CreatedAt = d.CreatedAt,
                UpdatedAt = d.UpdatedAt,
            })
            .SingleOrDefaultAsync(ct);

        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<IReadOnlySet<string>> GetExistingAliasesAsync(IReadOnlyCollection<string> aliases, CancellationToken ct)
    {
        if (aliases.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var parsed = aliases.Select(DatasetAlias.Create).ToList();
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var found = await dbContext.Datasets
            .AsNoTracking()
            .Where(d => parsed.Contains(d.Alias))
            .Select(d => d.Alias.Value)
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new HashSet<string>(found, StringComparer.Ordinal);
    }
}
