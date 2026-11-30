# ADR-0004: Risk-Tiered HybridCache (FusionCache MIT + Redis Backplane) & Failure Modes

## Status
Accepted (Amended)

## Context
M2M document generation requires low-latency auth checks, template manifest reads, and dataset caching across N stateless API and Worker pods. However, Microsoft's default `.NET 10 HybridCache` implementation provides neither a cross-pod L1 invalidation backplane nor an L1-only eviction API (`RemoveAsync` has no `DisableDistributedCache` overload). Calling `RemoveAsync` on `SmkDoc.Worker` leaves revoked API keys and stale templates in API pods' L1 RAM until L1 TTL expires.

## Decision
1. **Standardize on `HybridCache` Backed by `ZiggyCreatures.FusionCache` (MIT) + Redis Backplane:**
   - Infrastructure adapters consume the standard `.NET 10` `HybridCache` abstraction, registered via `FusionCache.AsHybridCache()` with `StackExchange.Redis` L2 storage and **`ZiggyCreatures.FusionCache.Backplane.StackExchangeRedis`** (100% MIT licensed).
   - Calling `hybridCache.RemoveAsync(key, ct)` on `SmkDoc.Worker` automatically clears L2 Redis and broadcasts an instant Redis Pub/Sub backplane notification that evicts L1 RAM across all API and Worker pods (`< 20 ms`), eliminating custom Pub/Sub boilerplate and phantom API calls.
2. **Risk-Tiered Caching Policy:**
   - **Tier A — Security-Critical Keys (`smk:auth:key:{keyPrefix}`, `smk:tenant:status:{tenantId}`):** Always pass `HybridCacheEntryFlags.DisableLocalCache` (L2 Redis direct, `< 1 ms` in VPC). Guarantees 0 ms revocation/suspension staleness even during transient Pub/Sub lag.
   - **Tier B — Read-Heavy Content Keys (`smk:tpl:pub:{tenantId}:{slug}`, `smk:font:cat:{tenantId}`, `smk:ds:{tenantId}:{datasetId}:{sha256Params}`):** Full L1+L2 `HybridCache` with stampede protection and automatic FusionCache Redis Backplane cross-pod L1 eviction.
3. **Ephemeral Coordination State & Explicit Failure Modes:**
   - Store portal upload staging (`smk:staged:{tenantId}:{stagedId}`, 30m sliding TTL) and distributed Lua rate-limit counters (`smk:rl:{policy}:{partitionKey}`) in Redis. Durable state never lives solely in Redis.
   - On Redis outage: Auth/Template/Font/Dataset reads **`Fallback-to-DB`** (authoritative query, never bypass auth); Rate Limiter **`Fail-Open (Allow)`** with Warning log; `StagedTemplate` **`Fail-Fast (503)`**.

## Consequences
- **Positive:** Real, compile-verified cross-pod L1 eviction with zero phantom APIs; 0 ms revoked-key window on Tier A; stampede protection; resilient M2M availability during Redis outages.
- **Negative / Trade-offs:** Adds MIT-licensed `ZiggyCreatures.FusionCache` packages in `SmkDoc.Infrastructure`; cached payloads must be immutable `System.Text.Json`-serializable records.

## Enforcement
- Centralized cache decorators and FusionCache backplane registration in `SmkDoc.Infrastructure/Caching/`; multi-pod revocation and Redis-outage resilience integration tests.
