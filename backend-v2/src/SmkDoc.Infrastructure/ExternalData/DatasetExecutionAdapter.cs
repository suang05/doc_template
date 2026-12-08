using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class DatasetExecutionAdapter(
    AppDbContext dbContext,
    ISecretEncryptor secretEncryptor,
    IConnectionHostValidator hostValidator,
    SqlDriverStrategyRegistry strategyRegistry,
    IOptions<EgressPolicyOptions> egressOptions) : IDatasetExecutionPort
{
    private const int MaxConcurrentPerTenant = 8;
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> TenantBulkheads = new();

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

        return await ExecuteResolvedAsync(request.TenantId, dataset, connection, request.Parameters, ct);
    }

    public async Task<DatasetExecutionResult> ExecuteByAliasAsync(
        Guid tenantId,
        string datasetAlias,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken ct)
    {
        var alias = DatasetAlias.Create(datasetAlias);
        Dataset dataset;
        DataConnection connection;
        await using (var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            dataset = await dbContext.Datasets.AsNoTracking().SingleOrDefaultAsync(d => d.Alias == alias, ct)
                ?? throw NotFoundException.For<Dataset>(alias.Value);
            connection = await dbContext.DataConnections.AsNoTracking().SingleOrDefaultAsync(c => c.Id == dataset.DataConnectionId, ct)
                ?? throw NotFoundException.For<DataConnection>(dataset.DataConnectionId.Value);
            await tx.CommitAsync(ct);
        }

        return await ExecuteResolvedAsync(tenantId, dataset, connection, parameters, ct);
    }

    public Task<DatasetCacheDescriptor?> FindDescriptorByAliasAsync(
        Guid tenantId,
        string datasetAlias,
        CancellationToken ct)
    {
        var alias = DatasetAlias.Create(datasetAlias);
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Datasets
                .AsNoTracking()
                .Where(d => d.Alias == alias)
                .Select(d => new DatasetCacheDescriptor(d.Id.Value, d.Version, d.CacheTtlSeconds))
                .SingleOrDefaultAsync(ct),
            ct);
    }

    private async Task<DatasetExecutionResult> ExecuteResolvedAsync(
        Guid tenantId,
        Dataset dataset,
        DataConnection connection,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken ct)
    {
        if (!connection.IsActive)
        {
            throw new BusinessRuleViolationException(
                $"Data connection '{connection.Name}' is inactive and cannot execute queries.",
                ErrorCodes.ResourceConflict);
        }

        ValidateParameterSchema(dataset.ParameterSchema, parameters);

        var plainConnectionString = secretEncryptor.Decrypt(connection.EncryptedConnectionString);
        var strategy = strategyRegistry.GetRequired(connection.Provider);
        var (host, port) = strategy.ExtractHostAndPort(plainConnectionString);
        var endpoint = await hostValidator.ResolveAndPinAsync(tenantId, host, port, ct);

        var input = new SqlQueryExecutionInput
        {
            PlainConnectionString = plainConnectionString,
            Endpoint = endpoint,
            Sql = dataset.SqlQueryTemplate,
            Parameters = parameters,
            MaxRows = egressOptions.Value.MaxDatasetRows,
        };

        var bulkhead = TenantBulkheads.GetOrAdd(tenantId, _ => new SemaphoreSlim(MaxConcurrentPerTenant, MaxConcurrentPerTenant));
        await bulkhead.WaitAsync(ct);
        try
        {
            return await ExecuteWithFaultTranslationAsync(connection.Provider, strategy, input, ct);
        }
        finally
        {
            bulkhead.Release();
        }
    }

    internal static async Task<DatasetExecutionResult> ExecuteWithFaultTranslationAsync(
        DatabaseProvider provider,
        ISqlDriverStrategy strategy,
        SqlQueryExecutionInput input,
        CancellationToken ct)
    {
        try
        {
            return await ExecuteWithSocketResetRetryAsync(strategy, input, ct);
        }
        catch (Exception ex) when (ex is not DomainException
            and not AppException
            and not SecurityViolationException
            && !(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            if (IsDatabaseTimeout(ex, ct))
            {
                throw new TimeoutException($"External dataset query on provider '{provider}' timed out.", ex);
            }

            if (ex is DbException or SocketException or IOException)
            {
                throw ExternalServiceException.Unavailable($"ExternalDatabase:{provider}", ex);
            }

            throw;
        }
    }

    private static async Task<DatasetExecutionResult> ExecuteWithSocketResetRetryAsync(
        ISqlDriverStrategy strategy,
        SqlQueryExecutionInput input,
        CancellationToken ct)
    {
        try
        {
            return await strategy.ExecuteReadOnlyAsync(input, ct);
        }
        catch (Exception ex) when (IsTransientSocketReset(ex) && !ct.IsCancellationRequested)
        {
            return await strategy.ExecuteReadOnlyAsync(input, ct);
        }
    }

    private static bool IsDatabaseTimeout(Exception ex, CancellationToken ct)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException || (current is OperationCanceledException && !ct.IsCancellationRequested))
            {
                return true;
            }

            if (current is DbException dbEx
                && (string.Equals(dbEx.SqlState, "57014", StringComparison.Ordinal)
                    || dbEx.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                    || dbEx.Message.Contains("timed out", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransientSocketReset(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SocketException or IOException)
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateParameterSchema(
        string parameterSchemaJson,
        IReadOnlyDictionary<string, object?> parameters)
    {
        if (string.IsNullOrWhiteSpace(parameterSchemaJson)
            || string.Equals(parameterSchemaJson.Trim(), "{}", StringComparison.Ordinal))
        {
            return;
        }

        var serialized = JsonSerializer.Serialize(parameters, PlatformJsonOptions.Default);
        var validation = TemplateSchemaEvaluator.ValidatePayload(parameterSchemaJson, serialized);
        if (validation.Valid)
        {
            return;
        }

        var errors = validation.Errors
            .Select(e => new FieldValidationError(
                e.JsonPointer == "/" ? "/datasetParams" : "/datasetParams" + e.JsonPointer,
                ErrorCodes.SchemaValidationFailed,
                e.Detail))
            .ToArray();

        throw DomainValidationException.FromErrors(
            "Dataset parameters failed JSON Schema validation.",
            errors,
            ErrorCodes.SchemaValidationFailed);
    }
}
