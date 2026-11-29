# 00 — AI Context & SSoT Specification Governance

<scope>
DocumentId: 00-governance
Role: Authoritative rules for structuring, authoring, evolving, and CI-validating `AGENTS.md`, `specs/playbooks/`, `specs/contracts/`, and `specs/adr/`.
</scope>

---

## 1. 3-Tier Cognitive-Anatomy Architecture & Anti-Monolith Ceilings

Specifications are optimized for **clarity, zero ambiguity, and task-scoped loading** — never over-compressed at the expense of concrete contracts or compile-verified Golden Skeletons. Ceilings below act as **anti-monolith safety guardrails** enforced by `npm run specs:check` (`tools/ci/check-specs.ps1`):

| Tier | Location | Purpose & Loading Rule | Safety Ceiling |
|---|---|---|---:|
| **Tier 0: Execution Kernel** | `AGENTS.md` | Always loaded. Identity, task router, iron rules, DoD, commands. | `<= 120 lines` |
| **Tier 1: Task Playbooks** | `specs/playbooks/01..06` | Task-sharded execution guides with complete Golden Skeletons. Load 1 per task. | `<= 280 lines` |
| **Tier 2: Lookup Contracts** | `specs/contracts/*` | Exact schemas, wire envelopes, topology, env vars, non-lintable traps. | `<= 240 lines` |
| **Decisions: Atomic ADRs** | `specs/adr/NNNN-*.md` | Immutable architectural trade-offs and enforcement pointers. | `<= 60 lines` |
| **Meta: Governance / Bridge** | `specs/00-governance.md`, `specs/migration-state.md` | Spec governance, ADR template, Git rules, temporary migration bridge. | `<= 120 lines` |

---

## 2. Authoring Laws (Zero-Duplication, High Fidelity & Shift-to-Machine)

1. **Zero-Duplication Law (1 Rule = 1 Canonical Home):** Never repeat rules across files. Never append `<ai_*_guardrails>` trap sections to Playbooks or Contracts; non-lintable traps live strictly in `specs/contracts/forbidden-shortcuts.md`.
2. **Clarity Over Artificial Compression:** Always include exact JSON field names, SQL signatures, C# Golden Skeletons, and compact Mermaid diagrams when omitting them would force an LLM to guess. Keep code readable across multiple lines (never minify C# onto 1 line to save lines).
3. **Shift-to-Machine Law:** Enforce deterministic syntax, API bans, complexity ceilings, and dependency rules in `.editorconfig`, `BannedSymbols.txt`, `SonarAnalyzer`, `VSTHRD`, `.semgrep/smk-rules.yml`, and `ArchitectureFirewallTests` — index them once in `forbidden-shortcuts.md §2`.
4. **Zero Textbook Fluff:** Omit generic lectures (GoF definitions, SOLID theory, C# PascalCase basics, AAA test theory) that frontier LLMs already know; focus 100% on project-specific invariants and canonical seams.
5. **Format Hygiene:**
   - 100% English (Thai allowed strictly in `domain-model-and-schema.md` glossary and Thai typography examples).
   - **Zero LaTeX math** (`$...$`, `\rightarrow`, `\le`); use plain ASCII/Unicode (`->`, `<=`, `>=`).
   - **Zero ASCII box art** (box-drawing borders); use compact Mermaid diagrams or Markdown tables.
   - **Compile-Verified Golden Snippets:** Every C# / SQL / TS snippet MUST comply 100% with project analyzers, Semgrep rules, and Architecture tests.
   - **Zero Retired Legacy Terms:** Never mention `Company`, `ProjectId`, `Project-Id`, `IMustHaveProject`, `BreakGlassGrant`, or `TemplateDraft` as active concepts.

---

## 3. ADR Governance & 5-Section Template

Create or amend an ADR in `specs/adr/{NNNN}-{kebab-case-title}.md` whenever:
- Adding, replacing, or retiring an infrastructure service, database engine, cache, queue broker, or core package.
- Changing tenant isolation boundaries, authentication/token lifecycle, concurrency/idempotency mechanics, or error/resilience policies.

Required 5 sections: `## Status`, `## Context`, `## Decision`, `## Consequences`, `## Enforcement`.

---

## 4. Two-Phase Spec Sync & Git Conventions

- **Spec Sync Verdict:** Never mutate `specs/` silently mid-coding. Report `[NO_SPEC_MUTATION_REQUIRED]`, `[STANDARD_GAP_DETECTED]`, or `[SPEC_ELEVATION_RECOMMENDED]` and await confirmation.
- **Branches:** `{type}/{kebab-summary}` (`feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `chore`).
- **Conventional Commits:** `<type>(<scope>): <imperative-summary>` (`<= 72` chars, no trailing period).
  - Scopes: `tenancy`, `identity`, `authoring`, `integration`, `rendering`, `api`, `worker`, `infra`, `domain`, `portal`, `specs`, `adr`, `ci`.
- **Atomic Commits:** Each commit leaves build + tests green; never mix unrelated module refactors or formatting sweeps with functional changes.
