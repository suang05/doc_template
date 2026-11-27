# ADR-0006: Two-Phase Optimistic Concurrency (`ETag`/`If-Match`) and Atomic Application Idempotency

## Status
Accepted

## Context
Multiple template authors and automated systems concurrently update templates, mappings, datasets, and job states, creating a high risk of lost updates. Simultaneously, M2M callers frequently retry `POST /api/v1/documents` and `POST /api/v1/document-jobs` on network timeouts, requiring strict idempotency so duplicate documents or batch jobs are never created. Previously, idempotency logic was split across three conflicting mechanisms (an MVC Action Filter, an Application Decorator, and manual command properties).

## Decision
1. **Two-Phase Explicit Optimistic Concurrency (`ETag: "v{version}"` / `If-Match`):**
   - Every mutable entity inherits `long Version = 1` from `BaseEntity<TId>`, incremented explicitly via `SetUpdated(now)` during domain mutations and configured as `.IsConcurrencyToken()` in EF Core.
   - Read responses emit strong `ETag: "v{version}"` headers (via `ETagResponseFilter`).
   - State-mutating requests (`PUT`, `PATCH`, `DELETE`, `:verb`) **must** supply `If-Match: "v{version}"` bound via `[FromIfMatch] long expectedVersion`. Missing `If-Match` returns `428 Precondition Required`.
   - **Phase 1 (Domain Pre-Check):** Aggregate mutation verbs call `EnsureVersionMatches(expectedVersion)` first; mismatches throw `ConcurrencyVersionMismatchException` $\rightarrow$ `412 Precondition Failed`.
   - **Phase 2 (Commit Check):** If a concurrent transaction commits mid-flight, EF Core throws `DbUpdateConcurrencyException`, which `UnitOfWork` translates to `412 Precondition Failed`.
2. **Single Application-Layer `IdempotencyBehavior`:**
   - Retire the MVC `IdempotencyFilter`. Enforce idempotency at a single SSoT location: `IdempotencyBehavior<TRequest, TResponse>` in the MediatR pipeline (registered **after** `ValidationBehavior`) for commands implementing `IIdempotentCommand`.
   - Deduplicate requests in PostgreSQL `idempotency_records` scoped by `(tenant_id, credential_id, idempotency_key)` with a SHA-256 request payload fingerprint:
     - Same key + identical fingerprint (completed) $\rightarrow$ replay stored result metadata.
     - Same key + different fingerprint $\rightarrow$ `422 Unprocessable Entity` (`IDEMPOTENCY_KEY_REUSED`).
     - Same key + currently in-flight $\rightarrow$ `409 Conflict` (`IDEMPOTENCY_IN_PROGRESS`) with `Retry-After`.

## Consequences
- **Positive:** Eliminates silent lost updates; unifies idempotency into a single testable pipeline behavior committed atomically with business state; prevents invalid (422) payloads from polluting idempotency keys.
- **Negative / Trade-offs:** All state-mutating API callers and Portal mutations must pass the `If-Match` header.

## Enforcement
- `IfMatchVersionModelBinder` & `ETagResponseFilter`
- Concurrency and Idempotency Testcontainers integration suites in `SmkDoc.IntegrationTests`
