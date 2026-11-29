# ADR-0006: Selective Two-Phase Optimistic Concurrency & Lease-Guarded Atomic Idempotency

## Status
Accepted (Amended)

## Context
Collaborative template/dataset authoring risks silent lost updates, whereas requiring `If-Match` on simple `DELETE` or `:cancel`/`:retry` actions creates caller friction. For M2M retries, storing idempotency completion in a separate 3rd transaction after `IUnitOfWork.CommitAsync` without a lease timeout risked permanent 24-hour `409 Conflict` lockouts or duplicate documents on pod crash.

## Decision
1. **Selective Two-Phase Optimistic Concurrency (`ETag: "v{version}"` / `If-Match`):**
   - Mutable entities inherit `long Version = 1` on `BaseEntity<TId>`, incremented via `SetUpdated(now)` with EF Core `.IsConcurrencyToken()`.
   - **Single ETag Emitter:** Versioned DTOs implement `IVersionedDto`; `ETagResponseFilter` emits `ETag: "v{version}"` automatically (Controllers never set `Response.Headers.ETag` manually).
   - **Selective `If-Match` Scope:** Require `[FromIfMatch] long expectedVersion` (`428` if missing, `412` on mismatch) strictly on collaborative mutations: `PUT/PATCH` and `POST :publish`/`:rollback` on `Template`, plus `PUT` on `Dataset` and `DataConnection`. Exempt `DELETE`, status toggles, and job `:cancel`/`:retry` (guarded by domain state transitions returning `409`).
2. **Lease-Guarded Atomic Idempotency (`IdempotencyBehavior` + `IIdempotencyScope`):**
   - Applies to M2M `IIdempotentCommand` creation endpoints (`POST /api/v1/documents`, `POST /api/v1/document-jobs`) scoped by `(tenant_id, credential_id, idempotency_key)` + SHA-256 `payload_fingerprint`.
   - **Tx1 (Acquire/Reclaim `< 2 ms`):** Atomic `INSERT ... ON CONFLICT DO UPDATE SET locked_until = @now + 60s WHERE status = 'in_progress' AND locked_until < @now`. Mismatched fingerprint -> `422 IDEMPOTENCY_KEY_REUSED`; active unexpired lock -> `409 IDEMPOTENCY_IN_PROGRESS` (`Retry-After: 2`); completed -> replay stored `response_json`.
   - **Tx2 (Atomic Completion):** Mark `status = 'completed'` and persist `response_json` inside the **same `IUnitOfWork.CommitAsync(ct)` transaction** as `Document`/`DocumentJob`. Release `in_progress` row with `CancellationToken.None` on pre-commit exceptions.

## Consequences
- **Positive:** Zero split-brain between business commit and idempotency; automatic recovery from crashed pods after 60s lease; ergonomic APIs; DRY ETag emission.
- **Negative / Trade-offs:** Collaborative Portal forms must forward `If-Match` and handle `412`/`428`.

## Enforcement
- `IfMatchVersionModelBinder`, `ETagResponseFilter`, and Testcontainers concurrency + idempotency lease-reclaim integration tests.
