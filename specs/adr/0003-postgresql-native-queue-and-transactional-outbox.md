# ADR-0003: Pluggable Queue/EventBus Ports with PostgreSQL Native Default (`SKIP LOCKED`) & Transactional Outbox

## Status
Accepted

## Context
The platform requires reliable asynchronous batch document generation (Pipeline C: `DocumentJob`) and guaranteed delivery of domain side effects (cross-pod Redis cache invalidation, customer webhooks via `IWebhookDispatcher`, and emails via `IEmailSender`). Hard-coding queue mechanics directly into Application handlers prevents scaling out to dedicated message brokers later, whereas deploying RabbitMQ or Kafka prematurely in single-cluster environments adds operational overhead and Dual-Write risks.

## Decision
1. **Pluggable Messaging & Notification Ports in `SmkDoc.Application`:**
   - Define technology-agnostic ports in `SmkDoc.Application/Common/Interfaces/`: `IDocumentJobQueue`, `IEventBus`, `IWebhookDispatcher`, and `IEmailSender`.
2. **Default PostgreSQL `FOR UPDATE SKIP LOCKED` & Transactional Outbox Adapter:**
   - In `SmkDoc.Infrastructure/Messaging/`, provide the default built-in implementation backed by PostgreSQL 17:
     - **Pipeline C Queue (`document_jobs`):** `DocumentJobWorker` claims due jobs via `FOR UPDATE SKIP LOCKED` with lease heartbeats (`lease_expires_at`), cooperative cancellation, and jittered exponential backoff retries.
     - **Transactional Outbox (`outbox_messages`):** `OutboxSaveChangesInterceptor` harvests pending `IDomainEvent` items inside `IUnitOfWork.CommitAsync(ct)` in the **same ACID transaction**. `OutboxRelayWorker` claims pending outbox rows and dispatches them to idempotent handlers (including `IEmailSender` and `IWebhookDispatcher`).
3. **Seamless Broker Scale-Out Path (RabbitMQ / Kafka Ready):**
   - Because `Domain` and `Application` depend strictly on `IDocumentJobQueue` and `IEventBus`, high-volume multi-service deployments can swap the DI registration in `SmkDoc.Infrastructure` to a RabbitMQ (MassTransit) or Kafka transport (fed by the Transactional Outbox) without modifying any business or application code.

## Consequences
- **Positive:** 100% ACID atomicity out-of-the-box with zero extra broker containers required initially; clean architectural seam ready for RabbitMQ/Kafka scale-out; unified Outbox delivery for both Webhooks and Emails.
- **Negative / Trade-offs:** All `INotificationHandler<TDomainEvent>` consumers must be idempotent (at-least-once delivery); PostgreSQL queue tables require autovacuum tuning and periodic retention cleanup (`RetentionCleanupWorker`).

## Enforcement
- `BannedSymbols.txt` banning unbounded in-memory `Channel.CreateUnbounded`
- `NetArchTest` verifying `SmkDoc.Application` depends only on `IDocumentJobQueue` / `IEventBus` abstractions
- Testcontainers integration tests verifying multi-worker `SKIP LOCKED` claiming and outbox atomicity
