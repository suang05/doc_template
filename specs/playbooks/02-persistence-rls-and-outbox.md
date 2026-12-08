# Playbook 02 — Persistence, PostgreSQL 17 RLS, Idempotency, Outbox & Audit Trail

<scope>
DocumentId: playbook-02-persistence-rls-and-outbox
Role: Execution guide for EF Core 10 configurations, Write Repositories, ReadModels, Dapper queries, migrations, PG 17 transaction-local RLS + `SECURITY DEFINER`, fingerprint-safe atomic Idempotency, Transactional Outbox, and `audit_logs` interceptor.
CompanionContracts: `../contracts/domain-model-and-schema.md`, `../contracts/config-and-env.md`
</scope>

---

## 1. Split Persistence Contract (Write Repository vs. ReadModel vs. `IUnitOfWork`)

- **Write Repository (`SmkDoc.Infrastructure/Persistence/Repositories/`):** Implements `SmkDoc.Domain/{Module}/I{Aggregate}Repository`. Methods: tracked `FindByIdAsync(..., CancellationToken ct)` returning `Task<T?>`, `ExistsBy*Async`, synchronous `void Add(T)` and `void Remove(T)`. **NEVER** expose `Update(T)` or `SaveChangesAsync`.
- **ReadModel (`SmkDoc.Infrastructure/Persistence/ReadModels/`):** Implements `SmkDoc.Application/Features/{Module}/Abstractions/I{Module}ReadModel`. Every query MUST use `.AsNoTracking()` and project directly to `*Dto` via `.Select(...)` (or Dapper) — never hydrate full Aggregate Roots for read endpoints.

```csharp
public sealed class UnitOfWork(AppDbContext dbContext) : IUnitOfWork
{
    public async Task<int> CommitAsync(CancellationToken ct)
    {
        try
        {
            return await dbContext.SaveChangesAsync(ct); // Aggregates + AuditLogs + Outbox + Idempotency in 1 Tx
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw PreconditionFailedException.VersionMismatch(ex); // Phase 2 race -> 412
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw ConflictException.FromUniqueConstraint(pg.ConstraintName, pg); // Deterministic uq_* -> 409
        }
    }
}
```

---

## 2. EF Core 10 & PostgreSQL 17 Query / Migration Rules

1. **Naming & JSONB:** Configure `.UseSnakeCaseNamingConvention()` globally. Map owned structured JSONB objects (`RenderProfile`, `TenantQuota`, `WebhookConfig`) using EF Core 10 `.ToJson()`, and immutable value-object collections (`DatasetBindings`, `AllowedEgressCidrs`) using explicit `jsonb` `HasConversion` + `ValueComparer` — never manual `text` serialization.
2. **Zero Lazy Loading & Split Queries:** Never enable `UseLazyLoadingProxies`. Chain `.AsSplitQuery()` whenever an Aggregate Repository `Include`s more than one child collection.
3. **Deterministic Pagination:** Clamp `PageSize` to `1..100` (default `20`), validate `?sort=` against an explicit allow-list, and ALWAYS append `.ThenBy(x => x.Id)` before `.Skip().Take()`. Unbounded `.ToListAsync(ct)` on tenant tables is banned.
4. **Concurrency Token Scope:** Configure `.IsConcurrencyToken()` strictly on `IConcurrencyAware` (`AggregateRoot<TId>` — the 9 mutable aggregates). Never configure `Version` on immutable `Entity<TId>` (`template_versions`, `document_versions`, `generation_logs`, `audit_logs`, `document_job_items`) or join/infra tables.
5. **Migration Discipline:** `Database.EnsureCreated()` and startup `MigrateAsync()` are banned in production. Run migrations via `SmkDoc.Migrator` using `ConnectionStrings__MigratorConnection` (`smk_migrator`), keeping schema changes backward-compatible with rolling deployments.

---

## 3. PostgreSQL 17 Transaction-Local RLS & `SECURITY DEFINER` Protocol

### 3.1 Role Separation & Transaction-Local Scope (`SET LOCAL`)
- **`smk_migrator`:** Owns tables/functions and runs migrations & `--seed-admin` only; never used by API or Worker pods.
- **`smk_app` (`NOSUPERUSER NOBYPASSRLS`):** Runtime role for `SmkDoc.Api` and `SmkDoc.Worker`.
- **Fail-Closed Policies (`FORCE ROW LEVEL SECURITY`):**
  ```sql
  -- 1. Standard Tenant Table Policy (templates, documents, datasets, etc.)
  ALTER TABLE templates ENABLE ROW LEVEL SECURITY;
  ALTER TABLE templates FORCE ROW LEVEL SECURITY;
  CREATE POLICY tenant_isolation_templates ON templates
      USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
      WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

  -- 2. Dual-Condition Append-Only Policy for audit_logs (supports Control-Plane tenant_id IS NULL without 42501)
  ALTER TABLE audit_logs ENABLE ROW LEVEL SECURITY;
  ALTER TABLE audit_logs FORCE ROW LEVEL SECURITY;
  REVOKE UPDATE, DELETE ON audit_logs FROM smk_app;
  CREATE POLICY audit_logs_select ON audit_logs FOR SELECT
      USING ((tenant_id IS NOT NULL AND tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
          OR current_setting('app.is_control_plane', true) = 'true');
  CREATE POLICY audit_logs_insert ON audit_logs FOR INSERT
      WITH CHECK ((tenant_id IS NOT NULL AND tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
          OR (tenant_id IS NULL AND current_setting('app.is_control_plane', true) = 'true'));
  ```
- **Transaction-Local Interceptor (Exact EF Core 10 Signatures — PgBouncer-Safe):** Override BOTH sync `TransactionStarted` and async `TransactionStartedAsync` returning `DbTransaction` / `ValueTask<DbTransaction>` (also override `TransactionUsed`/`TransactionUsedAsync` if attaching external transactions), and set `Database.AutoTransactionBehavior = AutoTransactionBehavior.Always` in `AppDbContext` so EF Core never skips `BEGIN` on single-statement `SaveChangesAsync()`. Sets BOTH `app.current_tenant_id` and `app.is_control_plane` (`is_local = true`) in 1 SQL round-trip (`IsControlPlane` is set strictly by `TenantResolutionMiddleware` on verified `SuperAdmin` `/api/v1/management/**` routes). For read-only Dapper queries without an explicit write tx, open a lightweight `ReadCommitted` tx or prepend the `set_config` statement in the same SQL batch.

```csharp
public sealed class TenantRlsTransactionInterceptor(ITenantContext tenantContext) : DbTransactionInterceptor
{
    public override DbTransaction TransactionStarted(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        using var cmd = CreateSetTenantCommand(connection, result);
        cmd.ExecuteNonQuery();
        return base.TransactionStarted(connection, eventData, result);
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken ct = default)
    {
        await using var cmd = CreateSetTenantCommand(connection, result);
        await cmd.ExecuteNonQueryAsync(ct);
        return await base.TransactionStartedAsync(connection, eventData, result, ct);
    }

    private DbCommand CreateSetTenantCommand(DbConnection connection, DbTransaction transaction)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true), set_config('app.is_control_plane', @isCtrl, true);";
        AddParam(cmd, "@tid", tenantContext.TryGetTenantId()?.Value.ToString("D") ?? string.Empty);
        AddParam(cmd, "@isCtrl", tenantContext.IsControlPlane ? "true" : "false");
        return cmd;
    }
}
```

### 3.2 The 3 Narrow `SECURITY DEFINER` Bootstrap / Claim Functions
Because `api_keys`, `tenant_members`, and `document_jobs` enforce `FORCE RLS` while auth lookup and cross-tenant worker claiming execute *before* `TenantId` is known, expose strictly 3 `SECURITY DEFINER` functions (`SET search_path = public, pg_temp`, owned by `smk_migrator`, `REVOKE ALL FROM PUBLIC`, `GRANT EXECUTE TO smk_app`):
1. `fn_resolve_api_key_by_prefix(p_key_prefix varchar)` -> returns 1 row `(id, tenant_id, secret_hmac_hash, scope, expires_at, revoked_at)`.
2. `fn_list_user_memberships(p_user_id uuid)` -> returns `(tenant_id, tenant_role)` for that user only.
3. `fn_claim_next_document_job(p_worker_id text, p_lease_seconds int)` -> atomic `FOR UPDATE SKIP LOCKED`:

```sql
CREATE OR REPLACE FUNCTION public.fn_claim_next_document_job(p_worker_id text, p_lease_seconds int)
RETURNS TABLE (job_id uuid, tenant_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
BEGIN
    RETURN QUERY
    WITH next_job AS (
        SELECT dj.id FROM public.document_jobs dj
        WHERE (dj.status = 'queued' AND dj.next_available_at <= NOW())
           OR (dj.status = 'running' AND dj.lease_expires_at < NOW())
        ORDER BY dj.created_at ASC FOR UPDATE SKIP LOCKED LIMIT 1
    )
    UPDATE public.document_jobs dj
    SET status = 'running', lease_owner = p_worker_id,
        lease_expires_at = NOW() + make_interval(secs => p_lease_seconds),
        attempt_count = dj.attempt_count + 1, updated_at = NOW()
    FROM next_job WHERE dj.id = next_job.id
    RETURNING dj.id, dj.tenant_id;
END;
$$;
REVOKE ALL ON FUNCTION public.fn_claim_next_document_job(text, int) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.fn_claim_next_document_job(text, int) TO smk_app;
```

---

## 4. Fingerprint-Safe Atomic Idempotency, Transactional Outbox & Mutation Audit

### 4.1 Atomic Idempotency (`IdempotencyBehavior` + `IIdempotencyScope`)
- **Tx1 (`< 2 ms`) — Never Overwrite `payload_fingerprint`:** Reclaim an expired `in_progress` lease ONLY when `payload_fingerprint = EXCLUDED.payload_fingerprint`. If `RETURNING` yields 0 rows, run a `SELECT` on `(tenant_id, credential_id, idempotency_key)` to return `acquired = false` with the original `payload_fingerprint`, `status`, and `response_json`:
  ```sql
  INSERT INTO idempotency_records
      (id, tenant_id, credential_id, idempotency_key, payload_fingerprint, status, locked_until, created_at, expires_at)
  VALUES (@id, @tenantId, @credentialId, @key, @fp, 'in_progress', @now + interval '60 seconds', @now, @now + interval '24 hours')
  ON CONFLICT (tenant_id, credential_id, idempotency_key)
  DO UPDATE SET locked_until = EXCLUDED.locked_until
  WHERE idempotency_records.status = 'in_progress'
    AND idempotency_records.locked_until < @now
    AND idempotency_records.payload_fingerprint = EXCLUDED.payload_fingerprint
  RETURNING id, status, payload_fingerprint, locked_until, response_json;
  ```
- **Tx2 (Atomic Completion):** Handler calls `idempotencyScope.SetResponse(dto)` before `unitOfWork.CommitAsync(ct)` so `Document` + `GenerationLog` + `OutboxMessage` + `IdempotencyRecord(Completed)` commit in **1 ACID transaction**. On pre-commit failure, `IdempotencyBehavior` deletes the `in_progress` row with `CancellationToken.None`.

```csharp
public sealed class IdempotencyBehavior<TRequest, TResponse>(
    ITenantContext tenantContext, IIdempotencyStore store, IIdempotencyScope scope, JsonSerializerOptions jsonOptions)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IIdempotentCommand
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var credentialId = tenantContext.CallerIdentity; // Binds @credentialId for uq_idempotency_records_tenant_id_credential_id_key
        var lease = await store.TryAcquireOrGetAsync(tenantId, credentialId, request.IdempotencyKey, request.PayloadFingerprint, ct);
        if (!lease.Acquired)
        {
            if (!string.Equals(lease.PayloadFingerprint, request.PayloadFingerprint, StringComparison.Ordinal))
                throw DomainValidationException.IdempotencyKeyReused(request.IdempotencyKey); // 422 (even after lease expiry)
            if (lease.Status == IdempotencyStatus.Completed)
                return JsonSerializer.Deserialize<TResponse>(lease.ResponseJson!, jsonOptions)!;
            throw ConflictException.IdempotencyInProgress(request.IdempotencyKey); // 409 + Retry-After: 2
        }

        scope.BindActiveRecord(lease.RecordId);
        try { return await next(); }
        catch { await store.ReleaseInProgressAsync(lease.RecordId, CancellationToken.None); throw; }
    }
}
```

### 4.2 Transactional Outbox & Mutation Audit Interceptors (`audit_logs`)
- **`OutboxSaveChangesInterceptor`:** In `SavingChangesAsync`, harvests `IDomainEvent` items from tracked `IHaveDomainEvents` entries, calls `ClearDomainEvents()`, and appends `OutboxMessage` rows (with W3C `traceId`) in the same ACID transaction.
- **`AuditSaveChangesInterceptor`:** In `SavingChangesAsync`, inspects added/modified/deleted `AggregateRoot` & `TenantMember` entries and appends immutable `AuditLog` rows to `audit_logs` stamped with `ITenantContext.CallerIdentity`, `ActorType` (`SuperAdmin`/`User`/`ApiKey`/`System`), `TenantId`, `Action`, `ResourceType`, `ResourceId`, and `TraceId` — guaranteeing every `SuperAdmin` cross-tenant and Control-Plane mutation is audited atomically (secrets/hashes redacted).

---

## 5. Selective Two-Phase Optimistic Concurrency

- **Required Scope (`[FromIfMatch] long expectedVersion` -> `428` if missing, `412` on mismatch):** Collaborative mutations ONLY — `PUT/PATCH`, `POST /versions`, and `POST :publish`/`:rollback` on `Template`, plus `PUT` on `Dataset` and `DataConnection`.
- **Exempt Scope:** `DELETE`, activate/suspend toggles, and job `:cancel`/`:retry` (enforced by domain state guards returning `409 Conflict`).
- **Two Phases:** Phase 1 `entity.EnsureVersionMatches(expectedVersion)` before mutating; Phase 2 EF Core `.IsConcurrencyToken()` catching mid-flight races (`DbUpdateConcurrencyException` -> `412`).
