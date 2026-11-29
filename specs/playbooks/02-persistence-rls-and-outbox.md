# Playbook 02 — Persistence, PostgreSQL 17 RLS, Idempotency & Outbox

<scope>
DocumentId: playbook-02-persistence-rls-and-outbox
Role: Execution guide for EF Core 10 configurations, Write Repositories, ReadModels, Dapper queries, migrations, PG 17 transaction-local RLS + `SECURITY DEFINER`, atomic Idempotency, and Transactional Outbox.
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
            return await dbContext.SaveChangesAsync(ct); // Persists tracked aggregates + Outbox + Idempotency atomically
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

1. **Naming & JSONB:** Configure `.UseSnakeCaseNamingConvention()` globally. Map structured JSONB (`RenderProfile`, `DatasetBindings`, `TenantQuota`, `WebhookConfig`, `VariableSchema`) using EF Core 10 `.ToJson()` or native `jsonb` — never manual `text` serialization.
2. **Zero Lazy Loading & Split Queries:** Never enable `UseLazyLoadingProxies`. Chain `.AsSplitQuery()` whenever an Aggregate Repository `Include`s more than one child collection.
3. **Deterministic Pagination:** Clamp `PageSize` to `1..100` (default `20`), validate `?sort=` against an explicit allow-list, and ALWAYS append `.ThenBy(x => x.Id)` before `.Skip().Take()`. Unbounded `.ToListAsync(ct)` on tenant tables is banned.
4. **Concurrency Token:** Configure `builder.Property(x => x.Version).IsConcurrencyToken();` on every `BaseEntity<TId>`.
5. **Migration Discipline:** `Database.EnsureCreated()` and startup `MigrateAsync()` are banned in production. Run migrations as an isolated deployment step using `ConnectionStrings__MigratorConnection` (`smk_migrator`), keeping schema changes backward-compatible with rolling deployments.

---

## 3. PostgreSQL 17 Transaction-Local RLS & `SECURITY DEFINER` Protocol

### 3.1 Role Separation & Transaction-Local Scope (`SET LOCAL`)
- **`smk_migrator`:** Owns tables/functions and runs migrations only; never used by API or Worker pods.
- **`smk_app` (`NOSUPERUSER NOBYPASSRLS`):** Runtime role for `SmkDoc.Api` and `SmkDoc.Worker`.
- **Fail-Closed Policy on Every Tenant Table (`FORCE ROW LEVEL SECURITY`):**
  ```sql
  ALTER TABLE templates ENABLE ROW LEVEL SECURITY;
  ALTER TABLE templates FORCE ROW LEVEL SECURITY;
  CREATE POLICY tenant_isolation_templates ON templates
      USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
      WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);
  ```
- **Transaction-Local Interceptor (PgBouncer-Safe):** PostgreSQL wipes `is_local = true` automatically on commit/rollback/abort. For read-only Dapper/ReadModel queries without an explicit write tx, open a lightweight `ReadCommitted` tx or prepend `SELECT set_config('app.current_tenant_id', @tid, true);` in the same SQL batch.

```csharp
public sealed class TenantRlsTransactionInterceptor(ITenantContext tenantContext) : DbTransactionInterceptor
{
    public override async Task TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, CancellationToken ct = default)
    {
        var tenantId = tenantContext.TryGetTenantId()?.Value.ToString("D") ?? string.Empty;
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = eventData.Transaction;
        cmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true);"; // true = SET LOCAL
        var p = cmd.CreateParameter();
        p.ParameterName = "@tid";
        p.Value = tenantId;
        cmd.Parameters.Add(p);
        await cmd.ExecuteNonQueryAsync(ct);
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
        attempt_count = dj.attempt_count + 1
    FROM next_job WHERE dj.id = next_job.id
    RETURNING dj.id, dj.tenant_id;
END;
$$;
REVOKE ALL ON FUNCTION public.fn_claim_next_document_job(text, int) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.fn_claim_next_document_job(text, int) TO smk_app;
```

---

## 4. Lease-Guarded Atomic Idempotency & Transactional Outbox

### 4.1 Atomic Idempotency (`IdempotencyBehavior` + `IIdempotencyScope`)
- **Tx1 (`< 2 ms`):** `INSERT INTO idempotency_records (...) ON CONFLICT (tenant_id, credential_id, idempotency_key) DO UPDATE SET locked_until = EXCLUDED.locked_until, payload_fingerprint = EXCLUDED.payload_fingerprint WHERE idempotency_records.status = 'in_progress' AND idempotency_records.locked_until < @now RETURNING ...;` (60s lease).
- **Tx2 (Atomic Completion):** Handler calls `idempotencyScope.SetResponse(dto)` before `unitOfWork.CommitAsync(ct)` so `Document` + `GenerationLog` + `OutboxMessage` + `IdempotencyRecord(Completed)` commit in **1 ACID transaction**.

```csharp
public sealed class IdempotencyBehavior<TRequest, TResponse>(
    ITenantContext tenantContext, IIdempotencyStore store, IIdempotencyScope scope, JsonSerializerOptions jsonOptions)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IIdempotentCommand
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var lease = await store.TryAcquireOrGetAsync(tenantId, request.IdempotencyKey, request.PayloadFingerprint, ct);
        if (!lease.Acquired)
        {
            if (!string.Equals(lease.PayloadFingerprint, request.PayloadFingerprint, StringComparison.Ordinal))
                throw DomainValidationException.IdempotencyKeyReused(request.IdempotencyKey); // 422
            if (lease.Status == IdempotencyStatus.Completed)
                return JsonSerializer.Deserialize<TResponse>(lease.ResponseJson!, jsonOptions)!; // Replay
            throw ConflictException.IdempotencyInProgress(request.IdempotencyKey); // 409 + Retry-After: 2
        }

        scope.BindActiveRecord(lease.RecordId);
        try { return await next(); }
        catch
        {
            await store.ReleaseInProgressAsync(lease.RecordId, CancellationToken.None); // Allow immediate retry
            throw;
        }
    }
}
```

### 4.2 Transactional Outbox (`OutboxSaveChangesInterceptor`)
```csharp
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is not AppDbContext db) return base.SavingChangesAsync(eventData, result, ct);
        var aggregates = db.ChangeTracker.Entries<IHaveDomainEvents>()
            .Where(e => e.Entity.DomainEvents.Count > 0).Select(e => e.Entity).ToList();
        var messages = aggregates.SelectMany(a => a.DomainEvents).Select(OutboxMessage.FromDomainEvent).ToList();
        foreach (var aggregate in aggregates) aggregate.ClearDomainEvents();
        if (messages.Count > 0) db.OutboxMessages.AddRange(messages);
        return base.SavingChangesAsync(eventData, result, ct);
    }
}
```

---

## 5. Selective Two-Phase Optimistic Concurrency

- **Required Scope (`[FromIfMatch] long expectedVersion` -> `428` if missing, `412` on mismatch):** Collaborative mutations ONLY — `PUT/PATCH` and `POST :publish`/`:rollback` on `Template`, plus `PUT` on `Dataset` and `DataConnection`.
- **Exempt Scope:** `DELETE`, activate/suspend toggles, and job `:cancel`/`:retry` (enforced by domain state guards returning `409 Conflict`).
- **Two Phases:** Phase 1 `entity.EnsureVersionMatches(expectedVersion)` before mutating; Phase 2 EF Core `.IsConcurrencyToken()` catching mid-flight races (`DbUpdateConcurrencyException` -> `412`).
