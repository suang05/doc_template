# ADR-0006: Selective Two-Phase Optimistic Concurrency (`ETag`/`If-Match`) and Atomic Application Idempotency

## Status
Accepted

## Context
Multiple template authors concurrently edit templates, mappings, schemas, and datasets, creating a risk of silent lost updates. However, forcing `If-Match` headers on simple `DELETE` operations (revoking an API key, removing a user) or job state transitions (`:cancel`, `:retry`) creates unnecessary caller friction. Simultaneously, M2M callers frequently retry `POST /api/v1/documents` and `POST /api/v1/document-jobs` on network timeouts, requiring strict idempotency so duplicate documents or batch jobs are never created.

## Decision
1. **Selective Two-Phase Optimistic Concurrency (`ETag: "v{version}"` / `If-Match`):**
   - Every mutable entity inherits `long Version = 1` from `BaseEntity<TId>`, incremented via `SetUpdated(now)` and configured as `.IsConcurrencyToken()` in EF Core.
   - **Selective Enforcement Scope:** Require `If-Match: "v{version}"` (`[FromIfMatch] long expectedVersion`, returning `428` if missing and `412` on mismatch) **strictly on collaborative authoring and configuration update endpoints** (`PUT/PATCH /api/v1/templates/{id}/**`, `PUT /api/v1/datasets/{id}`, `PUT /api/v1/data-connections/{id}`).
   - **Exemptions:** Do **not** require `If-Match` on `DELETE` endpoints, activate/suspend toggles, or job `:cancel` / `:retry` actions (governed naturally by domain state-transition guards returning `409 Conflict`).
2. **Single Application-Layer `IdempotencyBehavior`:**
   - Enforce idempotency at a single SSoT location: `IdempotencyBehavior<TRequest, TResponse>` in the MediatR pipeline (registered **after** `ValidationBehavior`) for M2M creation commands implementing `IIdempotentCommand` (`POST /api/v1/documents`, `POST /api/v1/document-jobs`).
   - Deduplicate requests in PostgreSQL `idempotency_records` scoped by `(tenant_id, credential_id, idempotency_key)` with a SHA-256 request payload fingerprint:
     - Same key + identical fingerprint (completed) $\rightarrow$ replay stored result metadata.
     - Same key + different fingerprint $\rightarrow$ `422 Unprocessable Entity` (`IDEMPOTENCY_KEY_REUSED`).
     - Same key + currently in-flight $\rightarrow$ `409 Conflict` (`IDEMPOTENCY_IN_PROGRESS`) with `Retry-After: 2`.

## Consequences
- **Positive:** Protects collaborative authoring from lost updates while keeping `DELETE` and `:cancel` APIs ergonomic for M2M and Portal callers; unifies idempotency into one testable pipeline behavior.
- **Negative / Trade-offs:** Collaborative update forms in the Portal must track the `ETag` / `version` field and pass `If-Match`.

## Enforcement
- `IfMatchVersionModelBinder` & `ETagResponseFilter` applied to collaborative update endpoints
- Concurrency and Idempotency Testcontainers integration suites in `SmkDoc.IntegrationTests`
