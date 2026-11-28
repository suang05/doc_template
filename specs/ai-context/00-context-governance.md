# 00 — AI Context Governance, SSoT Authoring Laws & ADR Lifecycle Standard

<context_scope>
DocumentId: 00-context-governance
Role: Meta-governance specification defining how `AGENTS.md`, `specs/ai-context/**`, and `specs/adr/**` are structured, authored, synchronized, and maintained as a zero-overlap Single Source of Truth (SSoT).
LoadCondition: "LOAD STRICTLY when creating, modifying, or auditing documentation inside `specs/` or `AGENTS.md`. Do NOT load during routine C# or TypeScript coding tasks."
PriorityOrder:
  1_UniversalStandard: Zero-Overlap Dry-Spec Rule, 3-Tier Content Priority, Single-Concept XML Semantic Tagging, and Form-Follows-Function representation law (Sections 1 & 2).
  2_SystemAndToolingStandard: Document Ownership Matrix across `00..10`/`portal/`/`adr/`, ADR 5-section template & lifecycle rules, and Cross-Spec Synchronization & Firewall Promotion checklist (Sections 3 & 4).
  3_DomainWorkflowApplication: AI meta-governance guardrails preventing documentation bloat, multi-standard drift, and unapproved spec mutations (Section 5).
</context_scope>

---

## 1. Core SSoT Engineering Laws (Zero-Overlap & Cognitive Anatomy)

<ssot_core_engineering_laws>
GovernancePrinciples:
  1_SingleOwnerZeroOverlapLaw:
    Rule: "Every architectural rule, schema, status code mapping, and naming convention MUST have exactly ONE authoritative owning section across the entire repository. Other documents may reference the owning file and section (`see 04-error-handling.md §2`) but must NEVER re-explain or copy the table."
  2_ThreeTierInternalPriorityOrder:
    Rule: "Inside every `specs/ai-context/` document, order content from foundational to specific:"
    Order:
      - "Tier 1 (Universal Engineering & Language Standards): Clean Architecture, DDD, SOLID, C# 14 / .NET 10 fundamentals."
      - "Tier 2 (System Service & Tooling Standards): EF Core 10, MediatR, HybridCache, FluentValidation, Polly v8, Testcontainers."
      - "Tier 3 (Domain Workflow & Guardrail Application): Specific SMK Document Platform rules and file-end AI guardrails."
  3_OneSectionOneXmlTagOneConcept:
    Rule: "Every top-level Markdown section (`## N. Title`) MUST wrap its body in a single cohesive XML semantic tag (`<descriptive_snake_case_tag>`) representing ONE distinct engineering concept. Never merge two unrelated topics into a single section or XML tag (prevents Transformer attention dilution)."
  4_ElevateToStandardsNeverExcuseLegacyDefects:
    Rule: "Specifications define the target production standard. Never weaken or warp a specification rule to excuse deprecated or broken legacy code (`Company`/`Project`, `BreakGlassGrant`, circular FKs, or in-memory queues)."
</ssot_core_engineering_laws>

---

## 2. "Form Follows Function" Representation Law (`DEC-16`)

<form_follows_function_representation_law>
# Strictly match the representation format to the cognitive nature of the document. Never force giant C# or SQL code dumps into policy or architecture specs.

| Representation Format | Permitted Document Scope | Mandatory Authoring Constraints |
|---|---|---|
| **Full Surgical C# AST Skeletons** (with `Required Types, Fields & Methods` + Dual Comments `// STEP N:` & `// <Why: ...>`) | **`02-design-patterns.md` ONLY** (and one 15-line canonical unit test in `09` / `NetArchTest` in `01`) | Used strictly where C# class/method structure IS the core subject. Never abbreviate required pattern members in `02-design-patterns.md`. |
| **Dense Invariant & Policy Matrices (Markdown Tables)** | **All Documents (`01..10`, `portal/`)** | Primary format for NFR budgets, RBAC policies, Redis keys/TTLs, Exception-to-HTTP mapping, DB schema blueprints, and library catalogs. |
| **1-Line Micro-Idioms (`❌ Bad` $\rightarrow$ `✅ Good`)** | **`05-coding-standard.md`, `06-conventions.md`, `07-anti-patterns.md`** | Show exact syntax contrasts in 1–2 lines inside table cells instead of multi-line boilerplate classes. |
| **Mermaid Architecture & State Diagrams** | **`01` (Layer Graph), `03` (C4 & Sequence), `08` (ER & State Diagrams)** | Use only supported Mermaid types (`flowchart`, `sequenceDiagram`, `stateDiagram-v2`, `erDiagram`) with quoted special-character labels. |
| **Canonical JSON Wire Schemas** | **`04` (RFC 9457 `ProblemDetails`), `06` (`ApiResponse<T>`), `08` (`manifest.json`)** | Show exact wire-level JSON property names (`camelCase`), ISO-8601 UTC timestamps, and UUID formats. |
</form_follows_function_representation_law>

---

## 3. Authoritative SSoT Ownership Matrix (`00..10`, `portal/`, `adr/`)

<ssot_document_ownership_matrix>
# Before adding any new rule, locate its single owning document below:

| Document Path | Single Authoritative Ownership Scope | What Must NEVER Be Added Here |
|---|---|---|
| **`AGENTS.md`** | Executive persona, tech stack summary, Task-to-Minimal-Context routing table, Iron Rules, DoD, and common CLI commands. | Detailed pattern skeletons, DB schema tables, or meta-rules on how to edit specs. |
| **`00-context-governance.md`** | Meta-rules for authoring, formatting, and synchronizing `specs/ai-context/**` and `specs/adr/**`. | Runtime C#/TypeScript coding or business domain rules. |
| **`01-architecture.md`** | Clean Architecture layer rules, 5-tier service decomposition, solution directory tree, 3-zone interface placement, 5 business modules, and core `NetArchTest` dependency tests. | Tactical C# pattern bodies, Redis TTLs, or REST route conventions. |
| **`02-design-patterns.md`** | GoF/Enterprise pattern decision matrix, layer-by-layer Surgical AST Skeletons (`D1..D3`, `A1..A4`, `I1..I5`, `P1..P2`), DI lifetime/disposal matrix, and banned patterns. | Database column definitions, Polly retry numbers, or Git conventions. |
| **`03-system-design.md`** | NFR budgets, C4 diagrams, Dual-Channel Auth & RBAC matrix, EF Core $\leftrightarrow$ PostgreSQL RLS handshake, Spool-Before-Commit, Redis `HybridCache` table, Idempotency & selective `If-Match`, Queue/Outbox/Worker roles, OTel/Health checks, Pipelines A/B/C, and ADR Index. | Long C# implementation classes or full HTTP status tables. |
| **`04-error-handling.md`** | Exception-Driven policy (no `Result<T>`), Canonical Exception-to-HTTP & Worker Classification matrix, RFC 9457 `ProblemDetails` contract, `[LoggerMessage]` & secret redaction, and Outbound Polly v8 Resilience matrix. | Success `2xx` `ApiResponse<T>` envelopes (owned by `06`). |
| **`05-coding-standard.md`** | Compiler/Roslyn gates, approved `libgdiplus`-free library matrix, C# 14 idioms, code-level SOLID/KISS/DRY/YAGNI, `"new" is Glue` & 5-way logic decomposition, async/CT, 2-tier validation, `System.Text.Json` & JSON Schema Draft 2020-12, EF Core 10 rules, memory/security guards, and LOC/complexity ceilings. | Lexical naming suffixes or PostgreSQL constraint naming (owned by `06`). |
| **`06-conventions.md`** | C# casing & role-based suffix taxonomy, PostgreSQL 17 `snake_case` & `uq_*` naming, MinIO object storage key patterns (`tenants/{tenantId}/...`), `.editorconfig` rules, REST URI/`:verb`/headers, HTTP `2xx` envelopes & OpenAPI 3.1 metadata, and English/Git Conventional Commits. | Error `4xx`/`5xx` mapping (owned by `04`) or C# language idioms (owned by `05`). |
| **`07-anti-patterns.md`** | Master symptom-first diagnostic router (`ID | Code Symptom | Impact | Fix + SSoT Link`) across Architecture, Data/EF, Async/Memory, Error/Concurrency, Security/Tenancy, and AI Behavioral/Legacy traps. | Re-explaining full standards or duplicating long code blocks. |
| **`08-domain-glossary.md`** | Platform positioning, Ubiquitous Language (TH $\leftrightarrow$ EN), 9 Aggregate Roots (+ `GenerationLog` & Redis-only `StagedTemplate`), 16-table PostgreSQL 17 Schema Blueprint, Cross-Format `DOCX/XLSX -> PDF` & Hybrid Data-Binding matrix, State Machines, Batch `PartiallySucceeded` + `manifest.json`, Two-Stage Variable policy, Universal Filters, and Multi-Locale/Thai typography. | Infrastructure adapter implementations or testing harness rules. |
| **`09-testing-quality.md`** | 4-Tier Testing Pyramid (banning EF `InMemory`), xUnit/`NSubstitute`/`FakeTimeProvider`/`*Builder` standards, Anti-Test-Bloat rules, Multi-Format Document Engine verification, Testcontainers PostgreSQL 17 RLS/Concurrency tests, `BannedSymbols.txt`, 11-Rule `CleanArchitectureTests`, and CI quality gates. | Production domain logic or deployment configuration. |
| **`10-integrations.md`** | Port/Adapter & fail-fast `*Options` governance, "Missing Secret $\rightarrow$ Halt & Ask" rule, integration contracts for Gotenberg 8, MinIO Gateway Egress, Redis 7, External Tenant SQL (5-Step SSRF IP-Pinning), Replay-Protected HMAC Webhooks, SMTP Email, and the `.env.example` Config Catalog. | Duplicate Redis TTL tables or Polly retry tables. |
| **`portal/01..02`** | Auxiliary Next.js 15 Support Portal architecture (`/api/proxy/*` BFF, `HttpOnly` cookie session, OpenAPI TypeScript codegen) and UI/Tailwind/TanStack Query/Zod conventions. | Core backend `.NET 10` M2M engine rules. |
</ssot_document_ownership_matrix>

---

## 4. ADR Lifecycle & Cross-Spec Synchronization Protocol

<adr_lifecycle_and_sync_protocol>

### 4.1 Architectural Decision Record (ADR) Format (`specs/adr/NNNN-kebab-case-title.md`)
- **Granularity:** `1 File = 1 Architectural Decision Record` numbered sequentially (`0001`, `0002`, ...).
- **Mandatory 5-Section Structure:**
  1. `## Status`: `Accepted` | `Superseded by ADR-XXXX` | `Deprecated`
  2. `## Context`: The architectural problem, NFR constraint, or failure mode being solved.
  3. `## Decision`: Numbered, concrete technical mandates.
  4. `## Consequences`: Honest `Positive` and `Negative / Trade-offs` bullets.
  5. `## Enforcement`: Exact automated gates (`BannedSymbols.txt`, `CleanArchitectureTests`, or `SmkDoc.IntegrationTests`) enforcing the decision.

### 4.2 Mandatory Cross-Spec Synchronization & Firewall Promotion Checklist
Whenever any specification in `specs/ai-context/` or `specs/adr/` is modified, the author MUST execute this 4-step verification before committing:
1. **Identifier & Number Parity Check:** Verify that all class/interface names (`I{Module}ReadModel`, `I{Aggregate}Repository`, `IStoragePort`), PostgreSQL table/column names (`08 §2.3`), Redis key patterns (`03 §5.1`), MinIO key paths (`06 §2.2`), and NFR ceilings (`<= 35 LOC`, `64 KB` spool, `<= 20 MB` template upload, `<= 5 MB` / `<= 500` batch items) match identically across every referencing file and ADR.
2. **ADR Index Synchronization:** If an ADR is added, renamed, or superseded, update the `ActiveAdrIndex` table in `03-system-design.md` (Section 10) in the same commit.
3. **Machine-Firewall Promotion (`Sync-to-Firewall`):** Whenever a new banned API, forbidden suffix, or structural invariant is introduced in `01..08`, promote it into `BannedSymbols.txt` or the 11-Rule `CleanArchitectureTests` matrix in `09-testing-quality.md` (Section 5.2) so the compiler/test suite enforces it automatically.
4. **Interactive Critique & Approval Gate:** When collaborating with the user on spec updates, always present a critical architectural critique and draft in chat for approval before writing changes to disk.
</adr_lifecycle_and_sync_protocol>

---

## 5. AI Meta-Governance Guardrails

<ai_meta_governance_guardrails>
Trap1_DuplicatingRulesAcrossMultipleSpecFiles:
  Symptom: "Copying the Exception-to-HTTP table from `04-error-handling.md` into `06-conventions.md`, or copying the Redis TTL table from `03-system-design.md` into `10-integrations.md`."
  WhyBad: "Creates multi-source maintenance drift where a future update modifies one table and leaves the copy stale (violates Section 1 `1_SingleOwnerZeroOverlapLaw`)."
  Guardrail: "Write each table in its single owning document (Section 3) and use explicit cross-references (`see 03-system-design.md §5.1`) everywhere else."

Trap2_ForcingLongCodeSkeletonsIntoPolicySpecs:
  Symptom: "Adding 80-line C# middleware classes or raw SQL scripts into `03-system-design.md`, `04-error-handling.md`, or `08-domain-glossary.md`."
  WhyBad: "Bloats token consumption and buries critical architectural invariants under imperative boilerplate (violates Section 2 `Form Follows Function`)."
  Guardrail: "Keep full C# Surgical AST Skeletons strictly in `02-design-patterns.md`. Use dense tables, Mermaid diagrams, and 1-line micro-idioms in all other specs."

Trap3_UpdatingAnAdrWithoutSyncingActiveSpecs:
  Symptom: "Changing a decision in `specs/adr/000X-*.md` without updating the corresponding rule in `specs/ai-context/01..10` (or vice versa)."
  WhyBad: "Causes contradictory instructions depending on whether an agent loads the ADR or the `ai-context` spec (violates Section 4.2)."
  Guardrail: "Always audit and update both the owning `ai-context` spec and the corresponding ADR in the same atomic commit."
</ai_meta_governance_guardrails>
