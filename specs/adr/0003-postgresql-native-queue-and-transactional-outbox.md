# ADR-0003: Pluggable Queue/EventBus Ports with PostgreSQL Native Default & Transactional Outbox

## Status
Accepted (Amended)

## Context
Pipeline C (`DocumentJob`) and post-commit side effects (cross-pod cache invalidation, M2M webhooks) require atomic durability without Dual-Write drift. Hard-coding queue mechanics into Application prevents broker scale-out later, while requiring RabbitMQ/Kafka on day one adds operational overhead.

## Decision
1. **Technology-Agnostic Ports in `SmkDoc.Application/Common/Interfaces/`:**
   - Define `IDocumentJobQueue`, `IEventBus`, and `IWebhookDispatcher` (outbound webhook delivery is the sole v2.0 external notification channel; transactional email is deferred to v2.1+).
2. **Default PostgreSQL 17 `SKIP LOCKED` & Transactional Outbox Adapter:**
   - **Pipeline C (`document_jobs`):** `DocumentJobWorker` claims due jobs atomically via `fn_claim_next_document_job` (`SECURITY DEFINER` executing `FOR UPDATE SKIP LOCKED`, preserving `FORCE RLS` on direct table reads), renews leases via `PeriodicTimer` heartbeats, honors `cancel_requested`, and retries transient failures with jittered exponential backoff (`MaxAttempts = 3`).
   - **Transactional Outbox (`outbox_messages`):** `OutboxSaveChangesInterceptor` harvests pending `IDomainEvent` records inside `IUnitOfWork.CommitAsync(ct)` in the exact same ACID transaction. `OutboxRelayWorker` relays events to idempotent `INotificationHandler<TDomainEvent>` consumers (including cache invalidation and `IWebhookDispatcher`).
3. **Broker Scale-Out Seam (RabbitMQ / Kafka Ready):**
   - High-volume deployments can swap `IDocumentJobQueue` / `IEventBus` registrations in `SmkDoc.Infrastructure/Messaging/` to RabbitMQ (MassTransit) or Kafka fed by the Outbox with zero changes to `Domain` or `Application`.

## Consequences
- **Positive:** 100% ACID atomicity out-of-the-box with zero extra broker containers; clean scale-out seam; RLS-safe job claiming.
- **Negative / Trade-offs:** All Outbox consumers must be idempotent (at-least-once delivery); queue/outbox tables require autovacuum tuning and retention cleanup (`RetentionCleanupWorker`).

## Enforcement
- `BannedSymbols.txt` banning `Channel.CreateUnbounded`; `ArchitectureFirewallTests` ensuring `Application` depends only on messaging ports; Testcontainers multi-worker `SKIP LOCKED` & Outbox atomicity tests.
