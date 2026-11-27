# ADR-0001: Clean Architecture with 5 Symmetric Modules and Single-Level Tenancy

## Status
Accepted

## Context
The SMK Document Platform (`smk-doc-server`) is a multi-tenant M2M enterprise document generation engine with an auxiliary support portal. Previously, the domain model suffered from terminology drift across `Company`, `Project` (`ProjectId`, `Project-Id`), and `Tenant`, while interfaces and infrastructure concerns were scattered across unaligned folders. Furthermore, multi-tenant data isolation requires defense-in-depth so that neither external callers nor internal platform operators (`SuperAdmin`) can accidentally leak or access foreign tenant data without an auditable trail.

## Decision
1. **Inward Clean Architecture & 5 Symmetric Business Modules:**
   - Enforce strict inward dependencies: `SmkDoc.Api` / `SmkDoc.Worker` (Driving Hosts) $\rightarrow$ `SmkDoc.Infrastructure` (Driven Adapters) $\rightarrow$ `SmkDoc.Application` (UseCases & Ports) $\rightarrow$ `SmkDoc.Domain` (Pure BCL Domain Core).
   - Partition all business capabilities symmetrically across all layers into 5 Bounded Context modules: **`Tenancy`**, **`Identity`**, **`Authoring`**, **`Integration`**, and **`Rendering`**.
2. **Single-Level `Tenant` Isolation Model:**
   - Unify tenancy under a single foundational Aggregate Root: **`Tenant`** (identified by `TenantId`). Retire the dual `Company`/`Project` hierarchy.
   - Data-Plane requests (`/api/v1/**` excluding `/management`, `/auth`, `/health`) must supply the `Tenant-Id` HTTP header verified at ingress middleware against the authenticated credential (`ApiKey` or `Bearer JWT`) and exposed via `ITenantContext`.
   - Data-Plane commands and request bodies must **never** accept `TenantId` from caller payloads.
3. **5-Layer Defense-in-Depth & Zero Standing Access (ZSA):**
   - **Layer 1 (Perimeter):** `TenantResolutionMiddleware` verifies credential-to-tenant binding and active tenant status.
   - **Layer 2 (ORM Read):** EF Core Global Query Filter on all `IMustHaveTenant` entities (fail-closed: unresolved tenant returns 0 rows; cross-tenant lookups return `404 Not Found` for anti-enumeration).
   - **Layer 3 (ORM Write):** `TenantWriteEnforcementInterceptor` validates `TenantId` ownership on every inserted/modified entity.
   - **Layer 4 (Database RLS):** PostgreSQL 17 `FORCE ROW LEVEL SECURITY` using `set_config('app.current_tenant_id', @id, true)` per connection/transaction under non-superuser runtime role `smk_app`.
   - **Layer 5 (Zero Standing Access):** `SuperAdmin` users have zero default access to Data-Plane tenant resources. Emergency support requires an explicit, time-boxed ($\le 4$ hours), audited `BreakGlassGrant`.

## Consequences
- **Positive:** Eliminates `Project` vs. `Tenant` confusion across the entire codebase; guarantees fail-closed multi-tenant isolation down to the PostgreSQL storage engine; prevents IDOR and enumeration attacks.
- **Negative / Trade-offs:** Background workers (`SmkDoc.Worker`) cannot rely on HTTP middleware and must explicitly open an `ITenantScope` (`tenantScope.BeginTenant(tenantId, ...)`) before querying tenant-scoped tables.

## Enforcement
- `NetArchTest` suite in `SmkDoc.Tests/Architecture/`
- Roslyn `BannedApiAnalyzers` (`BannedSymbols.txt` banning `.IgnoreQueryFilters()`)
- Testcontainers PostgreSQL RLS & Zero Standing Access integration tests (`SmkDoc.IntegrationTests`)
