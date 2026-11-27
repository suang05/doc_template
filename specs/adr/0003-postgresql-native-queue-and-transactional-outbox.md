# ADR-0003: PostgreSQL Native Job Queue (`SKIP LOCKED`) and Transactional Outbox

## Status
Accepted

## Context
The platform requires reliable asynchronous batch document generation (Pipeline C: `DocumentJob`) and guaranteed delivery of domain side effects (cross-pod Redis cache invalidation and customer webhooks). Introducing an external message broker (RabbitMQ, Kafka, or Redis Streams) creates a Dual-Write consistency gap between PostgreSQL state commits and broker publishing, while adding operational complexity.

## Decision
1. **PostgreSQL `FOR UPDATE SKIP LOCKED` for Pipeline C (`document_jobs`):**
   - Persist asynchronous jobs directly in PostgreSQL (`document_jobs` and `document_job_items`).
   - `DocumentJobWorker` instances claim due jobs atomically using `FOR UPDATE SKIP LOCKED` with a time-bounded lease (`lease_expires_at`), periodic heartbeat lease renewal, cooperative cancellation checking, and jittered exponential backoff retries.
2. **Transactional Outbox for Domain Events (`outbox_messages`):**
   - Aggregate Roots record domain events in memory during state transitions (`AddDomainEvent`).
   - `OutboxSaveChangesInterceptor` harvests all pending domain events inside `IUnitOfWork.CommitAsync(ct)` and inserts them into `outbox_messages` within the **exact same ACID database transaction**.
   - `OutboxRelayWorker` claims pending outbox rows via `FOR UPDATE SKIP LOCKED` and publishes them to idempotent MediatR `INotificationHandler<TDomainEvent>` handlers.
3. **Prohibition of External Brokers & Fire-and-Forget:**
   - External brokers (RabbitMQ, Kafka, Hangfire, MassTransit) and in-memory fire-and-forget channels (`Channel.CreateUnbounded`, `Task.Run`) for business/audit state are strictly prohibited.

## Consequences
- **Positive:** 100% ACID atomicity between business state, job queuing, and event publishing; zero lost jobs or ghost events on rollback; simplified infrastructure operations.
- **Negative / Trade-offs:** All `INotificationHandler<TDomainEvent>` consumers must be idempotent (at-least-once delivery); queue tables require aggressive PostgreSQL autovacuum tuning and retention cleanup (`RetentionCleanupWorker`).

## Enforcement
- `BannedSymbols.txt` banning `Channel.CreateUnbounded`
- `NetArchTest` forbidding direct event publishing inside Command Handlers
- Testcontainers integration tests verifying multi-worker `SKIP LOCKED` claiming and outbox atomicity
