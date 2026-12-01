using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmkDoc.Application.Common.Interfaces;

namespace SmkDoc.Infrastructure.Persistence.Interceptors;

public sealed class TenantRlsTransactionInterceptor(ITenantContext tenantContext) : DbTransactionInterceptor
{
    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        using var cmd = CreateSetTenantCommand(connection, result);
        cmd.ExecuteNonQuery();
        return base.TransactionStarted(connection, eventData, result);
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = CreateSetTenantCommand(connection, result);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return await base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
    }

    public override DbTransaction TransactionUsed(
        DbConnection connection,
        TransactionEventData eventData,
        DbTransaction result)
    {
        using var cmd = CreateSetTenantCommand(connection, result);
        cmd.ExecuteNonQuery();
        return base.TransactionUsed(connection, eventData, result);
    }

    public override async ValueTask<DbTransaction> TransactionUsedAsync(
        DbConnection connection,
        TransactionEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = CreateSetTenantCommand(connection, result);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return await base.TransactionUsedAsync(connection, eventData, result, cancellationToken);
    }

    private DbCommand CreateSetTenantCommand(DbConnection connection, DbTransaction transaction)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true), set_config('app.is_control_plane', @isCtrl, true);";
        AddParameter(cmd, "@tid", tenantContext.TryGetTenantId()?.Value.ToString("D") ?? string.Empty);
        AddParameter(cmd, "@isCtrl", tenantContext.IsControlPlane ? "true" : "false");
        return cmd;
    }

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var param = command.CreateParameter();
        param.ParameterName = name;
        param.Value = value;
        command.Parameters.Add(param);
    }
}
