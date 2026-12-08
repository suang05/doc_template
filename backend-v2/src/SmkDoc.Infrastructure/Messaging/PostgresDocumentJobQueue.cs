using System.Data;
using Dapper;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Infrastructure.Messaging;

public sealed class PostgresDocumentJobQueue(
    NpgsqlDataSource dataSource,
    ITenantContext tenantContext) : IDocumentJobQueue, IDocumentJobLeaseController
{
    private const string ClaimSql =
        "SELECT job_id AS JobId, tenant_id AS TenantId FROM public.fn_claim_next_document_job(@WorkerId, @LeaseSeconds);";

    private const string SetLocalRlsSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', 'false', true);";

    private const string RenewLeaseSql =
        """
        UPDATE document_jobs
        SET lease_expires_at = NOW() + make_interval(secs => @LeaseSeconds),
            updated_at = NOW()
        WHERE id = @JobId
          AND status = 'Running'
          AND lease_owner = @WorkerId;
        """;

    private const string CheckCancelSql =
        "SELECT cancel_requested FROM document_jobs WHERE id = @JobId;";

    private const string RequestCancelSignalSql =
        """
        UPDATE document_jobs
        SET cancel_requested = true,
            updated_at = NOW()
        WHERE id = @JobId
          AND status = 'Running';
        """;

    public Task EnqueueAsync(Guid jobId, Guid tenantId, CancellationToken ct) =>
        Task.CompletedTask;

    public async Task<ClaimedJob?> TryClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken ct)
    {
        var leaseSeconds = Math.Clamp((int)Math.Ceiling(leaseDuration.TotalSeconds), 15, 600);
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var row = await conn.QuerySingleOrDefaultAsync<ClaimedJobRow>(
            new CommandDefinition(ClaimSql, new { WorkerId = workerId, LeaseSeconds = leaseSeconds }, cancellationToken: ct));

        return row is null ? null : new ClaimedJob(row.JobId, row.TenantId);
    }

    public async Task RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken ct)
    {
        var leaseSeconds = Math.Clamp((int)Math.Ceiling(leaseDuration.TotalSeconds), 15, 600);
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await BindTenantRlsAsync(conn, tx, ct);

        await conn.ExecuteAsync(
            new CommandDefinition(
                RenewLeaseSql,
                new { JobId = jobId, WorkerId = workerId, LeaseSeconds = leaseSeconds },
                tx,
                cancellationToken: ct));

        await tx.CommitAsync(ct);
    }

    public async Task<bool> IsCancelRequestedAsync(Guid jobId, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await BindTenantRlsAsync(conn, tx, ct);

        var canceled = await conn.QuerySingleOrDefaultAsync<bool>(
            new CommandDefinition(CheckCancelSql, new { JobId = jobId }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return canceled;
    }

    public async Task RequestCancelSignalAsync(Guid jobId, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await BindTenantRlsAsync(conn, tx, ct);

        await conn.ExecuteAsync(
            new CommandDefinition(RequestCancelSignalSql, new { JobId = jobId }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }

    private Task<int> BindTenantRlsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct) =>
        conn.ExecuteAsync(
            new CommandDefinition(
                SetLocalRlsSql,
                new { Tid = tenantContext.TryGetTenantId()?.Value.ToString("D") ?? string.Empty },
                tx,
                cancellationToken: ct));

    private sealed record ClaimedJobRow(Guid JobId, Guid TenantId);
}
