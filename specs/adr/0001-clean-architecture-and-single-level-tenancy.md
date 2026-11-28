# ADR-0001: Clean Architecture with 5 Symmetric Modules and Single-Level Tenancy

## Status
Accepted

## Context
The SMK Document Platform (`smk-doc-server`) is a multi-tenant M2M enterprise document generation engine with an auxiliary support portal. Previously, the domain model suffered from terminology drift across `Company`, `Project` (`ProjectId`, `Project-Id`), and `Tenant`, while interfaces and infrastructure concerns were scattered across unaligned folders. Furthermore, the previous `BreakGlassGrant` workflow added nearly 20 files of bureaucratic ceremony for internal application support engineers (`SuperAdmin`) managing tenant workspaces.

## Decision
1. **Inward Clean Architecture & 5 Symmetric Business Modules:**
   - Enforce strict inward dependencies: `SmkDoc.Api` / `SmkDoc.Worker` (Driving Hosts) $\rightarrow$ `SmkDoc.Infrastructure` (Driven Adapters) $\rightarrow$ `SmkDoc.Application` (UseCases & Ports) $\rightarrow$ `SmkDoc.Domain` (Pure BCL Domain Core).
   - Partition all business capabilities symmetrically across all layers into 5 Bounded Context modules: **`Tenancy`**, **`Identity`**, **`Authoring`**, **`Integration`**, and **`Rendering`**.
2. **Single-Level `Tenant` Isolation Model:**
   - Unify tenancy under a single foundational Aggregate Root: **`Tenant`** (identified by `TenantId`). Retire the dual `Company`/`Project` hierarchy and retire the over-engineered `BreakGlassGrant` aggregate.
   - Data-Plane requests (`/api/v1/**` excluding `/management`, `/auth`, `/health`) must supply the `Tenant-Id` HTTP header verified at ingress middleware against the authenticated credential (`ApiKey` or `Bearer JWT`) and exposed via `ITenantContext`.
   - Data-Plane commands and request bodies must **never** accept `TenantId` from caller payloads.
3. **4-Layer Defense-in-Depth & Audited SuperAdmin Support:**
   - **Layer 1 (Perimeter):** `TenantResolutionMiddleware` verifies credential-to-tenant binding and active tenant status. Regular portal users without membership in the requested `Tenant-Id` receive `404 Not Found` (anti-enumeration). `SuperAdmin` accounts may switch into any active `Tenant-Id` for operational support, with every mutation audited under their `CallerIdentity`.
   - **Layer 2 (ORM Read):** EF Core Global Query Filter on all `IMustHaveTenant` entities (fail-closed: unresolved tenant returns 0 rows).
   - **Layer 3 (ORM Write):** `TenantWriteEnforcementInterceptor` validates `TenantId` ownership on every inserted/modified entity.
   - **Layer 4 (Database RLS & Bootstrap Functions):** PostgreSQL 17 `FORCE ROW LEVEL SECURITY` using `TenantRlsConnectionInterceptor` (`set_config('app.current_tenant_id', @tenantId, false)` on connection open and resetting to `''` on connection close/pool return per `03-system-design.md §3.2`) under non-superuser runtime role `smk_app` (`NOSUPERUSER NOBYPASSRLS`). Pre-tenant auth bootstrap (`api_keys` prefix lookup, `tenant_members` user workspace listing) and cross-tenant `document_jobs` queue claiming execute strictly through narrow `SECURITY DEFINER` PostgreSQL functions (`fn_resolve_api_key_by_prefix`, `fn_list_user_tenants`, `fn_claim_next_document_job` with `SET search_path = public, pg_temp`) granted `EXECUTE` only to `smk_app`.

## Consequences
- **Positive:** Eliminates `Project` vs. `Tenant` confusion across the entire codebase; removes `BreakGlassGrant` bloat while retaining full auditability; guarantees fail-closed multi-tenant isolation down to the PostgreSQL storage engine.
- **Negative / Trade-offs:** Background workers (`SmkDoc.Worker`) cannot rely on HTTP middleware and must explicitly open an `ITenantScope` (`tenantScope.BeginTenant(tenantId, ...)`) before querying tenant-scoped tables.

## Enforcement
- `NetArchTest` suite in `SmkDoc.Tests/Architecture/`
- Roslyn `BannedApiAnalyzers` (`BannedSymbols.txt` banning `.IgnoreQueryFilters()`)
- Testcontainers PostgreSQL RLS integration tests (`SmkDoc.IntegrationTests`)
