using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class DatasetExecutionAdapter(
    AppDbContext dbContext,
    ISecretEncryptor secretEncryptor,
    IConnectionHostValidator hostValidator,
    SqlDriverStrategyRegistry strategyRegistry,
    IOptions<EgressPolicyOptions> egressOptions) : IDatasetExecutionPort
{
    public async Task<DatasetExecutionResult> ExecuteAsync(DatasetExecutionRequest request, CancellationToken ct)
    {
        var datasetId = (DatasetId)request.DatasetId;

        Dataset dataset;
        DataConnection connection;
        await using (var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            dataset = await dbContext.Datasets.AsNoTracking().SingleOrDefaultAsync(d => d.Id == datasetId, ct)
                ?? throw NotFoundException.For<Dataset>(request.DatasetId);
            connection = await dbContext.DataConnections.AsNoTracking().SingleOrDefaultAsync(c => c.Id == dataset.DataConnectionId, ct)
                ?? throw NotFoundException.For<DataConnection>(dataset.DataConnectionId.Value);
            await tx.CommitAsync(ct);
        }

        if (!connection.IsActive)
        {
            throw new BusinessRuleViolationException(
                $"Data connection '{connection.Name}' is inactive and cannot execute queries.",
                ErrorCodes.ResourceConflict);
        }

        var plainConnectionString = secretEncryptor.Decrypt(connection.EncryptedConnectionString);
        var strategy = strategyRegistry.GetRequired(connection.Provider);
        var (host, port) = strategy.ExtractHostAndPort(plainConnectionString);
        var endpoint = await hostValidator.ResolveAndPinAsync(request.TenantId, host, port, ct);

        return await strategy.ExecuteReadOnlyAsync(
            new SqlQueryExecutionInput
            {
                PlainConnectionString = plainConnectionString,
                Endpoint = endpoint,
                Sql = dataset.SqlQueryTemplate,
                Parameters = request.Parameters,
                MaxRows = egressOptions.Value.MaxDatasetRows,
            },
            ct);
    }
}
