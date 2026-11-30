# ADR-0006: Selective Two-Phase Optimistic Concurrency & Lease-Guarded Atomic Idempotency

## Status
Accepted (Amended)

## Context
Collaborative template/dataset authoring risks silent lost updates, whereas requiring `If-Match` on simple `DELETE` or `:cancel`/`:retry` actions creates caller friction. For M2M retries, storing idempotency completion in a separate 3rd transaction without a lease timeout risked 24-hour `409` lockouts, while overwriting `payload_fingerprint` on lease reclaim would mask `422 IDEMPOTENCY_KEY_REUSED` violations.

## Decision
1. **Selective Two-Phase Optimistic Concurrency (`ETag: "v{version}"` / `If-Match`):**
   - Mutable aggregate roots inherit `AggregateRoot<TId>` (`IConcurrencyAware` exposing `long Version = 1`), incremented via `SetUpdated(now)` with EF Core `.IsConcurrencyToken()`. Immutable/append-only `Entity<TId>` rows do not carry `Version`.
   - **Single ETag Emitter:** Versioned DTOs implement `IVersionedDto`; `ETagResponseFilter` emits `ETag: "v{version}"` automatically (Controllers never set `Response.Headers.ETag` manually).
   - **Selective `If-Match` Scope:** Require `[FromIfMatch] long expectedVersion` (`428` if missing, `412` on mismatch) strictly on collaborative mutations: `PUT/PATCH` and `POST :publish`/`:rollback` on `Template`, plus `PUT` on `Dataset` and `DataConnection`. Exempt `DELETE`, status toggles, and job `:cancel`/`:retry` (guarded by domain state transitions returning `409`).
2. **Fingerprint-Safe Lease-Guarded Atomic Idempotency (`IdempotencyBehavior` + `IIdempotencyScope`):**
   - Applies to M2M `IIdempotentCommand` creation endpoints (`POST /api/v1/documents`, `POST /api/v1/document-jobs`) scoped by `(tenant_id, credential_id, idempotency_key)` + SHA-256 `payload_fingerprint`.
   - **Tx1 (Acquire/Reclaim `< 2 ms`):** Atomic `INSERT ... ON CONFLICT DO UPDATE SET locked_until = EXCLUDED.locked_until WHERE status = 'in_progress' AND locked_until < @now AND payload_fingerprint = EXCLUDED.payload_fingerprint RETURNING ...`. Never overwrite `payload_fingerprint`. If 0 rows returned, read the existing row to distinguish `422 IDEMPOTENCY_KEY_REUSED`, `Completed` replay, or active `409 IDEMPOTENCY_IN_PROGRESS` (`Retry-After: 2`).
   - **Tx2 (Atomic Completion):** Mark `status = 'completed'` and persist `response_json` inside the **same `IUnitOfWork.CommitAsync(ct)` transaction** as `Document`/`DocumentJob`. Release `in_progress` row with `CancellationToken.None` on pre-commit exceptions.

## Consequences
- **Positive:** Zero split-brain; zero fingerprint-overwrite bypass after lease expiry; automatic crash recovery after 60s; ergonomic APIs; DRY ETag emission.
- **Negative / Trade-offs:** Collaborative Portal forms must forward `If-Match` and handle `412`/`428`.

## Enforcement
- `IfMatchVersionModelBinder`, `ETagResponseFilter`, and Testcontainers concurrency + idempotency lease-reclaim & fingerprint-mismatch integration tests.
