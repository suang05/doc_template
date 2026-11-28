# Portal 01 — Next.js 15 BFF Architecture, Session Security, Tenant Context & Studio Flows

<context_scope>
DocumentId: portal-01-architecture
Role: Authoritative SSoT for the auxiliary Web Portal (`frontend-v2`) architecture: Next.js 15 App Router topology, Backend-for-Frontend (BFF) `/api/proxy/[...path]` security boundary, HttpOnly cookie JWT + Refresh Token rotation, Single-Level Tenant workspace switching, OpenAPI 3.1 TypeScript codegen, and Template Studio Dual-Mode Preview flows.
LoadCondition: "LOAD STRICTLY when working on `frontend-v2/**`. Do NOT load for backend `.NET 10` M2M tasks."
PriorityOrder:
  1_UniversalStandard: Server-First App Router boundary, BFF Zero-Browser-Token security law, and OpenAPI contract-driven type safety (Sections 1 & 2).
  2_SystemAndToolingStandard: BFF Proxy header injection (`Authorization`, `Tenant-Id`, `If-Match`), silent refresh token rotation, and Single-Level Tenant workspace routing (Sections 2 & 3).
  3_DomainWorkflowApplication: Two-Step `StagedTemplate` upload & Dual-Mode (`Html` + `Pdf`) Live Preview Studio pipeline, and AI portal architecture guardrails (Sections 4 & 5).
DoNotDuplicateHere:
  - Backend C# Clean Architecture & PostgreSQL RLS rules -> see `../01-architecture.md` & `../03-system-design.md`
  - React component structure, TanStack Query keys, Zod & Tailwind rules -> see `./02-portal-conventions.md`
</context_scope>

---

## 1. Portal Role & Next.js 15 App Router Layer Topology

<portal_role_and_topology>
ArchitecturalRole:
  Positioning: "`frontend-v2` is an auxiliary **Backoffice Authoring Studio & Tenant Administration Portal** consuming `SmkDoc.Api` (`/api/v1/**`). Zero business domain rules or database connections exist in `frontend-v2`."
  TechStackBaseline: "Next.js 15 (App Router, React 19), TypeScript 5.x (`strict: true`), Tailwind CSS v4 + shadcn/ui, TanStack Query v5, React Hook Form + Zod, Monaco Editor (for HTML/Scriban & JSON Schema authoring), and `openapi-typescript`."

DirectoryStructure:
```text
frontend-v2/
├── src/
│   ├── app/
│   │   ├── (auth)/login/                 # Public login page
│   │   ├── (control-plane)/management/   # SuperAdmin only (/api/v1/management/**)
│   │   ├── (data-plane)/                 # Tenant-scoped views (templates, datasets, jobs, logs, settings)
│   │   └── api/
│   │       ├── auth/                     # BFF login, logout, refresh, & active-tenant cookie handlers
│   │       └── proxy/[...path]/route.ts  # Single BFF proxy forwarding to SmkDoc.Api (/api/v1/*)
│   ├── features/                         # Feature modules mirroring backend: tenancy, identity, authoring, integration, rendering
│   └── shared/
│       ├── api/                          # schema.d.ts (OpenAPI generated) + typed BFF fetch client & RFC 9457 ProblemDetails parser
│       ├── components/ui/                # Design system primitives (shadcn/ui)
│       └── lib/                          # Pure formatting & utility functions
```
</portal_role_and_topology>

---

## 2. BFF Proxy Security Boundary (`/api/proxy/[...path]`) & Token Rotation

<bff_security_and_token_rotation>
ZeroBrowserTokenLaw:
  Invariant: "Access JWTs, Refresh Tokens, and M2M API Keys must NEVER be exposed to client-side JavaScript (`localStorage`, `sessionStorage`, or non-HttpOnly cookies)."
  CookieContract:
    - "`smk_access_token`: `HttpOnly; Secure; SameSite=Strict; Path=/; Max-Age=900` (15 minutes)"
    - "`smk_refresh_token`: `HttpOnly; Secure; SameSite=Strict; Path=/api/auth; Max-Age=604800` (7 days)"
    - "`smk_active_tenant_id`: `HttpOnly; Secure; SameSite=Strict; Path=/` (UUID of the currently selected Data-Plane `Tenant`)"

```mermaid
sequenceDiagram
    participant UI as Browser Client Component
    participant BFF as Next.js BFF (/api/proxy/[...path])
    participant API as SmkDoc.Api (:8080/api/v1/*)

    UI->>BFF: fetch('/api/proxy/templates', { credentials: 'same-origin' })
    BFF->>BFF: Read HttpOnly cookies (smk_access_token, smk_active_tenant_id)
    BFF->>API: Forward request + Authorization: Bearer <jwt> + Tenant-Id: <uuid> (+ If-Match / ETag passthrough)
    alt 401 Unauthorized (Expired Access JWT)
        BFF->>API: POST /api/v1/auth/refresh (with smk_refresh_token)
        alt Refresh Succeeds (Token Rotated)
            API-->>BFF: New Access JWT + New Refresh Token
            BFF->>BFF: Update HttpOnly cookies & retry original request once
            BFF-->>UI: 200 OK (ApiResponse<T> + ETag header)
        else Refresh Fails / Reuse Detected
            BFF-->>UI: Clear auth cookies + 401 redirect to /login
        end
    else 2xx / 4xx / 5xx Response
        API-->>BFF: ApiResponse<T>, FileStream, or RFC 9457 ProblemDetails
        BFF-->>UI: Stream response + preserve status, Content-Type & ETag headers
    end
```
</bff_security_and_token_rotation>

---

## 3. Single-Level `Tenant` Workspace Switching & OpenAPI Codegen

<tenant_workspace_and_openapi_codegen>
WorkspaceIsolationRules:
  1_SingleLevelTenantModel:
    Rule: "The Portal operates strictly on the Single-Level `Tenant` model (`08-domain-glossary.md §1.1`). Zero references to `Company`, `Project`, `ProjectId`, or `BreakGlassGrant` are permitted."
  2_TenantResolutionFlow:
    Rule: "After authentication, fetch `GET /api/proxy/auth/me/tenants` to list the user's active `(tenantId, tenantName, tenantSlug, tenantRole)` memberships. Selecting a workspace updates the `smk_active_tenant_id` cookie and invalidates all Data-Plane TanStack Query caches (`queryClient.clear()`)."
  3_SuperAdminControlAndSupportAccess:
    Rule: "`SuperAdmin` users can access `(control-plane)/management/**` (which calls `/api/v1/management/**` without a `Tenant-Id` header) and may switch into any active `Tenant` workspace on the Data Plane for operational support without a break-glass approval workflow."

OpenApiContractCodegen:
  Rule: "Never hand-write TypeScript interfaces for backend DTOs or `ProblemDetails`. Generate `src/shared/api/schema.d.ts` directly from `SmkDoc.Api`'s OpenAPI 3.1 specification (`/openapi/v1.json`) via `openapi-typescript` (`npm run api:gen`)."
</tenant_workspace_and_openapi_codegen>

---

## 4. Template Authoring Studio: `StagedTemplate`, Selective `If-Match` & Dual-Mode Preview

<authoring_studio_workflows>
StudioWorkflows:
  1_TwoStepStagedTemplateUpload:
    Step1_StageAndScan: "Uploading a `.html`, `.docx`, or `.xlsx` file in the Studio dispatches `POST /api/proxy/staged-templates` (`multipart/form-data`), returning `{ stagedId, extractedVariables, inferredVariableSchema }` cached in Redis for 30 minutes."
    Step2_ReviewAndCommit: "The author reviews/edits the inferred JSON Schema Draft 2020-12 and `RenderProfile` (`PageSize`, `Orientation`, `MarginsMm`, `HeaderHtml`/`FooterHtml`, `DefaultLocale`), then commits to `POST /api/proxy/templates` (or `POST /api/proxy/templates/{id}/versions`)."
  2_SelectiveIfMatchOptimisticConcurrency:
    Rule: "When loading a `Template`, `Dataset`, or `DataConnection` for editing, capture the `version` property (or `ETag: \"v{version}\"` header). Pass `If-Match: \"v{version}\"` on all `PUT`/`PATCH` and `:publish` mutations. On `412 Precondition Failed`, display a non-destructive conflict alert prompting the author to reload the latest version."
  3_DualModeLivePreview (`POST /api/proxy/documents/preview`):
    FastHtmlMode (`OutputFormat: "Html"`, `~10–25ms`): "Triggered on debounced editor changes (`300ms`). Renders the returned HTML inside `<iframe sandbox=\"allow-same-origin\" srcDoc={html} />` (**NEVER** enable `allow-scripts` in the preview iframe)."
    PrintAccuratePdfMode (`OutputFormat: "Pdf"`, `~400–800ms`): "Triggered on explicit 'Preview PDF' action (or page-setup change). Streams the Gotenberg-rendered `application/pdf` blob into the PDF preview pane to verify A4/Landscape pagination, running headers/footers, and Thai word-breaking."
</authoring_studio_workflows>

---

## 5. AI Portal Architecture Guardrails

<ai_portal_architecture_guardrails>
Trap1_StoringTokensInLocalStorageOrDirectBackendCalls:
  Symptom: "Reading/writing JWTs in `localStorage` or calling `http://localhost:8080/api/v1/...` directly from browser components."
  WhyBad: "Exposes tokens to XSS extraction and breaks CORS / BFF cookie rotation (violates Section 2)."
  Guardrail: "Route 100% of client requests through `/api/proxy/...` and keep tokens strictly inside `HttpOnly` cookies managed by `/api/auth/*`."

Trap2_EnablingScriptsInPreviewIframe:
  Symptom: "Rendering `OutputFormat: \"Html\"` preview using `dangerouslySetInnerHTML` or `<iframe sandbox=\"allow-scripts allow-same-origin\">`."
  WhyBad: "Allows untrusted template HTML to execute XSS inside the authenticated Portal origin (violates Section 4 `3_DualModeLivePreview`)."
  Guardrail: "Always isolate HTML preview inside `<iframe sandbox=\"allow-same-origin\" srcDoc={renderedHtml} />` with scripts strictly disabled."

Trap3_RetainingStaleQueryCacheAcrossTenantSwitch:
  Symptom: "Switching `smk_active_tenant_id` without clearing the TanStack Query `QueryClient` cache (or omitting `tenantId` from query keys)."
  WhyBad: "Flashes previous tenant's templates or logs in the UI after switching workspaces (violates Section 3)."
  Guardrail: "Include `activeTenantId` at the root of all Data-Plane query keys (`[activeTenantId, 'templates', ...]`) and invoke `queryClient.clear()` on tenant switch."
</ai_portal_architecture_guardrails>
