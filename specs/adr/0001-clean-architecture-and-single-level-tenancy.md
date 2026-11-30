# ADR-0001: Clean Architecture, 5 Symmetric Modules & Single-Level Tenant RLS

## Status
Accepted (Amended)

## Context
`smk-doc-server` is a multi-tenant M2M document platform with an auxiliary Next.js Support Portal. Legacy code suffered from `Company`/`Project` drift, a 20-file `BreakGlassGrant` ceremony, scattered folders, and session-scoped RLS risks (`is_local = false`) that also deadlocked pre-tenant auth lookups and cross-tenant worker job claiming.

## Decision
1. **Inward Clean Architecture & 5 Symmetric Modules:**
   - Strict inward dependencies: `SmkDoc.Api` / `SmkDoc.Worker` / `SmkDoc.Migrator` -> `SmkDoc.Infrastructure` -> `SmkDoc.Application` -> `SmkDoc.Domain` (pure BCL only).
   - `SmkDoc.Api` binds HTTP inputs into `*Request` contracts and passes primitive `Guid` values into Application Commands/Queries so `SmkDoc.Api` has zero dependency on `SmkDoc.Domain` outside the Composition Root.
   - Partition all layers symmetrically into 5 Bounded Contexts: `Tenancy`, `Identity`, `Authoring`, `Integration`, `Rendering`.
2. **Single-Level `Tenant` Model & Audited SuperAdmin:**
   - Unify tenancy under Aggregate Root `Tenant` (`TenantId`). Retire `Company`, `Project`, `ProjectId`, `BreakGlassGrant`, and `TemplateDraft`.
   - Data-Plane requests (`/api/v1/**` excl. `/management`, `/auth`, `/health`) require the `Tenant-Id` header verified against the credential (`ApiKey` or `Bearer JWT`) and exposed via `ITenantContext`. Never accept `TenantId` in Data-Plane request bodies or routes.
   - Non-member or unknown `Tenant-Id` lookups return `404 Not Found` (anti-enumeration). `SuperAdmin` may switch into any active `Tenant-Id`; **every state mutation** (Data Plane and Control Plane) writes an append-only row into `audit_logs` stamped with `CallerIdentity`, `ActorType`, `TenantId`, and `TraceId`.
3. **4-Layer Defense-in-Depth & Transaction-Local PG 17 RLS:**
   - **Layer 1 (Perimeter):** `TenantResolutionMiddleware` verifies credential-to-tenant binding and active status.
   - **Layer 2 (ORM Read):** EF Core Global Query Filter on all `IMustHaveTenant` entities (fail-closed).
   - **Layer 3 (ORM Write):** `TenantWriteEnforcementInterceptor` enforces `TenantId` ownership on inserts/updates.
   - **Layer 4 (PG 17 Transaction-Local RLS):** Split roles `smk_migrator` (DDL owner) and `smk_app` (`NOSUPERUSER NOBYPASSRLS`). Enable `FORCE ROW LEVEL SECURITY` on tenant tables using transaction-local `SELECT set_config('app.current_tenant_id', @tid, true), set_config('app.is_control_plane', @isCtrl, true);` (`TenantRlsTransactionInterceptor`, PgBouncer-safe). `audit_logs` uses a dual-condition RLS policy permitting `tenant_id IS NULL` inserts and platform-wide reads strictly when `app.is_control_plane = 'true'` (plus `REVOKE UPDATE, DELETE` from `smk_app`). Pre-tenant/cross-tenant bootstrap operations (`api_keys`, `tenant_members`, `document_jobs` claim) execute strictly through 3 narrow `SECURITY DEFINER` functions (`SET search_path = public, pg_temp`) granted to `smk_app`.

## Consequences
- **Positive:** Zero `Project`/`Tenant` confusion; zero `Api -> Domain` coupling; fail-closed RLS safe under connection pooling; 100% verifiable `SuperAdmin` mutation audit trail in `audit_logs`.
- **Negative / Trade-offs:** Workers must open an `AsyncServiceScope` and call `ITenantScope.BeginTenant(...)` after claiming a job; 3 SQL `SECURITY DEFINER` functions must be maintained in migrations.

## Enforcement
- 12-Rule `ArchitectureFirewallTests` (`SmkDoc.Tests/Architecture/`), `BannedSymbols.txt` (banning `.IgnoreQueryFilters()`), and Testcontainers PG 17 RLS tests running as `smk_app`.
