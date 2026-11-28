# ADR-0004: Multi-Tier Redis HybridCache and Distributed Coordination

## Status
Accepted

## Context
High-throughput M2M document generation requires sub-millisecond validation of API keys, tenant active status, quotas, and immutable published template manifests across multiple stateless API and Worker pods. Ad-hoc per-feature caching classes (separate in-memory vs. Redis implementations) caused cache inconsistency across pods and risked cache stampedes (Thundering Herd) when hot keys expired.

## Decision
1. **Standardize on .NET 10 `HybridCache` (L1 In-Memory + L2 Redis 7):**
   - Use `Microsoft.Extensions.Caching.Hybrid` (`HybridCache`) backed by Redis 7 as the single caching abstraction for:
     1. Tenant & API Key authentication metadata (`smk:auth:key:{keyPrefix}`, `smk:tenant:status:{tenantId}`) — configured with **`HybridCacheEntryFlags.DisableLocalCache`** (L2 Redis only, `< 0.5ms`) so key revocations and tenant suspensions take effect across all pods in `0ms` with zero stale L1 RAM window.
     2. Immutable published template manifests & font catalogs (`smk:tpl:pub:{tenantId}:{slug}`, `smk:font:cat:{tenantId}`) — L1 + L2 cached with cross-pod L1 eviction via Redis Pub/Sub channel `smk:cache:evict`.
     3. External dataset query results (`smk:ds:{tenantId}:{datasetId}:{sha256Params}`)
   - Leverage `HybridCache` built-in stampede protection so concurrent cache misses coalesce into a single upstream DB/storage fetch.
2. **Ephemeral State & Distributed Rate Limiting in Redis:**
   - Store temporary portal template upload sessions (`StagedTemplate`: `smk:staged:{tenantId}:{stagedId}`, TTL 30m) and distributed rate-limit counters (`smk:rl:{policy}:{partitionKey}`) in Redis.
3. **Zero System-of-Record in Redis & Fail-Open Resilience:**
   - Redis must **never** be the sole system of record for durable business state or completed idempotency records (which live in PostgreSQL).
   - If Redis becomes temporarily unreachable, read caches (Auth, Template, Dataset) and rate limiters must **Fail-Open** (fallback to PostgreSQL with circuit-breaker protection) so M2M document generation remains available.

## Consequences
- **Positive:** Eliminates custom cache wrapper duplication; prevents cache stampedes under burst M2M load; ensures cross-pod cache coherence via Outbox-driven invalidation.
- **Negative / Trade-offs:** Cached payloads must be immutable records cleanly serializable by `System.Text.Json`.

## Enforcement
- Centralized key naming & TTL configuration in `SmkDoc.Infrastructure/Caching/`
- Resilience integration tests verifying graceful fallback when Redis is unavailable
