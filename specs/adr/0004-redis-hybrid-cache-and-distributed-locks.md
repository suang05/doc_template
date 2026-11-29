# ADR-0004: Risk-Tiered Redis 7 HybridCache, Cross-Pod L1 Invalidation & Failure Modes

## Status
Accepted (Amended)

## Context
M2M document generation requires low-latency auth checks, template manifest reads, and dataset caching across N stateless API and Worker pods. However, `.NET 10 HybridCache` does NOT include a built-in cross-pod L1 invalidation backplane: calling `RemoveAsync` on `SmkDoc.Worker` leaves revoked API keys and suspended tenants alive in API pods' L1 RAM until L1 TTL expires.

## Decision
1. **Risk-Tiered `.NET 10 HybridCache` Policy (Backed by Redis 7):**
   - **Tier A — Security-Critical Keys (`smk:auth:key:{keyPrefix}`, `smk:tenant:status:{tenantId}`):** Always pass `HybridCacheEntryFlags.DisableLocalCache` (L2 Redis direct, `< 1 ms` in VPC). Guarantees 0 ms revocation/suspension staleness across all API pods.
   - **Tier B — Read-Heavy Content Keys (`smk:tpl:pub:{tenantId}:{slug}`, `smk:font:cat:{tenantId}`, `smk:ds:{tenantId}:{datasetId}:{sha256Params}`):** Enable L1+L2 `HybridCache` with stampede protection PLUS a Redis Pub/Sub invalidation backplane (`smk:cache:invalidate` subscribed by `CacheInvalidationSubscriber` on every pod calling L1-only eviction — or swap in `FusionCache` implementing `HybridCache` with built-in Redis Backplane).
2. **Ephemeral Coordination State in Redis:**
   - Store portal upload staging (`smk:staged:{tenantId}:{stagedId}`, 30m sliding TTL) and distributed Lua rate-limit counters (`smk:rl:{policy}:{partitionKey}`) in Redis.
3. **Zero System-of-Record in Redis & Explicit Failure Modes:**
   - Durable business state and completed idempotency records live strictly in PostgreSQL.
   - On Redis outage: Auth/Template/Font/Dataset reads **`Fallback-to-DB`** (authoritative query, never bypass auth); Rate Limiter **`Fail-Open (Allow)`** with Warning log; `StagedTemplate` **`Fail-Fast (503)`**.

## Consequences
- **Positive:** Eliminates revoked-key L1 security windows across pods; prevents cache stampedes; keeps M2M generation resilient during Redis outages.
- **Negative / Trade-offs:** Cached payloads must be immutable `System.Text.Json`-serializable records; Tier B requires Pub/Sub subscriber wiring.

## Enforcement
- Centralized cache decorators and key/TTL options in `SmkDoc.Infrastructure/Caching/`; multi-pod revocation and Redis-outage resilience integration tests.
