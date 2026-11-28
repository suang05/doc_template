# Portal 02 — Next.js 15 UI Conventions, TanStack Query, RFC 9457 Forms & Tailwind Standards

<context_scope>
DocumentId: portal-02-conventions
Role: Authoritative SSoT for `frontend-v2` coding conventions: Server vs. Client Component boundaries, TanStack Query v5 key & mutation standards, React Hook Form + Zod + RFC 9457 JSON Pointer error mapping, Tailwind CSS v4 / shadcn/ui rules, and TypeScript strictness gates.
LoadCondition: "LOAD STRICTLY when authoring or reviewing TypeScript/React code inside `frontend-v2/**`."
PriorityOrder:
  1_UniversalStandard: TypeScript strictness (`zero any`), Server/Client component boundary, and file/naming conventions (Section 1).
  2_SystemAndToolingStandard: TanStack Query v5 data fetching & cache invalidation, React Hook Form + Zod + RFC 9457 `422` field error binding, and Tailwind v4 / accessibility rules (Sections 2, 3 & 4).
  3_DomainWorkflowApplication: AI frontend coding guardrails (Section 5).
DoNotDuplicateHere:
  - BFF Proxy `/api/proxy/*`, cookie auth, & Studio workflows -> see `./01-portal-architecture.md`
  - Backend REST wire envelopes & RFC 9457 ProblemDetails contract -> see `../04-error-handling.md` & `../06-conventions.md`
</context_scope>

---

## 1. TypeScript Strictness, Component Boundaries & Naming Conventions

<typescript_and_component_conventions>
TypeScriptAndComponentRules:
  1_ZeroAnyAndStrictNullChecks:
    Rule: "`tsconfig.json` enforces `\"strict\": true`, `\"noUncheckedIndexedAccess\": true`. Using `any`, `@ts-ignore`, or manual duplicate DTO interfaces (instead of `components['schemas']['...']` from `schema.d.ts`) is prohibited."
  2_ServerVsClientComponents:
    Rule: "Default to React Server Components (RSC) for page shells and layouts (`app/**/page.tsx`). Add `'use client'` strictly on leaf interactive components (`*Form.tsx`, `*StudioEditor.tsx`, `*DataTable.tsx`)."
  3_NamingAndFileLayout:
    - "React Components: `PascalCase.tsx` (`TemplateVersionBadge.tsx`, `DatasetQueryEditor.tsx`)."
    - "Hooks & Utilities: `camelCase.ts` (`useTemplates.ts`, `parseProblemDetails.ts`)."
    - "Routes & Folders: `kebab-case` (`app/(data-plane)/data-connections/page.tsx`)."
    - "Component Size Ceiling: Keep component files `<= 250 LOC`; extract sub-components or custom hooks (`use*`) when state/handlers grow."
</typescript_and_component_conventions>

---

## 2. Data Fetching & Mutation Standards (`TanStack Query v5`)

<tanstack_query_standards>
QueryAndMutationRules:
  1_TenantScopedQueryKeyFactory:
    Rule: "Define deterministic query key factories per feature (`features/{module}/api/queryKeys.ts`) with `tenantId` as the first element on all Data-Plane queries: `templateKeys.detail(tenantId, templateId) => ['tenant', tenantId, 'templates', templateId] as const`."
  2_NoRawUseEffectFetching:
    Rule: "Fetching API data inside `useEffect` is banned. Always use `useQuery` / `useSuspenseQuery` for reads and `useMutation` for writes."
  3_MutationInvalidationAndETagSync:
    Rule: "On `useMutation.onSuccess`, invalidate the affected collection and detail query keys (`queryClient.invalidateQueries(...)`) so the UI immediately reflects the incremented `version` (`ETag: \"v{newVersion}\"`)."
</tanstack_query_standards>

---

## 3. Forms, Validation (`Zod`) & RFC 9457 JSON Pointer Error Mapping

<forms_zod_and_rfc9457_mapping>
FormHandlingStandard:
  1_ClientPreValidation:
    Rule: "All forms use `react-hook-form` with `@hookform/resolvers/zod` validating required fields, slug regex (`^[a-z0-9]+(?:-[a-z0-9]+)*$`), and numeric ranges before submitting."
  2_Rfc9457ProblemDetailsFieldMapping:
    Rule: "When the BFF proxy returns a `4xx`/`5xx` response (`Content-Type: application/problem+json`), parse it as `ProblemDetails` (`../04-error-handling.md §3`):"
    BehaviorByStatus:
      - "`422 Unprocessable Entity` with `errors[]`: Map each RFC 6901 JSON Pointer (`\"/slug\"` -> `\"slug\"`, `\"/variables/0/name\"` -> `\"variables.0.name\"`) directly onto the form field via `form.setError(fieldPath, { message: entry.detail })`."
      - "`409 Conflict` / `412 Precondition Failed`: Display an inline destructive alert banner with `problem.detail` (and a 'Reload Latest' action on `412`)."
      - "`500` / `503` / `504`: Show a toast notification displaying the coarsened `problem.detail` and copyable `problem.traceId` for support debugging."
</forms_zod_and_rfc9457_mapping>

---

## 4. UI Styling (`Tailwind CSS v4` + `shadcn/ui`) & Thai Typography in Portal

<tailwind_and_ui_standards>
UiAndAccessibilityRules:
  1_DesignTokensAndShadcnPrimitives:
    Rule: "Use `shadcn/ui` (Radix UI primitives) and semantic Tailwind CSS v4 theme tokens (`bg-background`, `text-foreground`, `border-border`, `text-destructive`) rather than hardcoded hex colors."
  2_ThaiFontStackInPortal:
    Rule: "Load `Sarabun` / `IBM Plex Sans Thai` via `next/font/google` in the root layout so Thai template names, dataset previews, and validation messages render crisply without layout shift."
  3_InteractiveStatesAndAccessibility:
    Rule: "Every data table and form must handle 4 explicit states (`Loading Skeleton`, `Empty State`, `Error Banner with Retry`, and `Data View`). Icon-only buttons require `aria-label`."
</tailwind_and_ui_standards>

---

## 5. AI Portal Convention Guardrails

<ai_portal_convention_guardrails>
Trap1_FetchingInUseEffectOrIgnoringProblemDetailsErrors:
  Symptom: "Using `useEffect(() => { fetch(...).then(...) }, [])` or displaying a generic `'Something went wrong'` alert instead of mapping RFC 9457 `problem.errors[]`."
  WhyBad: "Causes race conditions, loses caching/deduplication, and hides field-level `422` validation pointers and `traceId` diagnostics (violates Sections 2 & 3)."
  Guardrail: "Use `useQuery` / `useMutation` via the typed BFF client and bind `422` `problem.errors` to `form.setError(...)`."

Trap2_OmittingIfMatchOnCollaborativeEditForms:
  Symptom: "Submitting `PUT /api/proxy/templates/{id}` or `PUT /api/proxy/datasets/{id}` without passing the loaded `version` into the `If-Match: \"v{version}\"` header."
  WhyBad: "Fails with `428 Precondition Required` (`PRECONDITION_REQUIRED`) at the backend controller (violates `01-portal-architecture.md §4`)."
  Guardrail: "Always pass `version` from the loaded `TemplateDto` / `DatasetDto` / `DataConnectionDto` into the mutation helper so `If-Match: \"v{version}\"` is sent automatically."
</ai_portal_convention_guardrails>
