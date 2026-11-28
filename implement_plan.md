# Implementation Plan — Phase 2: Core Prompt Blueprint Optimization (`specs/core/`)
> Master Reference: `MASTER_PLAN_LIVING_BLUEPRINT_EVOLUTION.md`  
> Active Status: In-Progress  
> Phase Scope: 100% dedicated to optimizing the 8 foundational specifications in `specs/core/`.

---

## 1. Phase Objective & Boundary
- **Core Objective:** Transform all 8 specifications in `specs/core/` into high token-density, compiler-grade "Living Architectural Blueprints" optimized for LLM cognitive mechanics. Eliminate narrative prose, human-centric history, concrete class dumps, and ambiguous "As-Is" code templates that trigger LLM Epistemic Inversion and Groundhog-Day loops.
- **Strict Scope Boundaries:**
  - **In-Scope:** The 8 core specifications in `specs/core/` (`system_topology.md`, `enterprise_security.md`, `naming_lexicon.md`, `anti_pattern_firewall.md`, `api_wire_contracts.md`, `ubiquitous_glossary.md`, `architecture_decisions.md`, `system_evolution_matrix.md`).
  - **Out-of-Scope (Deferred to Phase 3 & 4):** Backend Clean Architecture specs (`specs/backend/`), Subsystems (`specs/backend/subsystems/`), Frontend specs (`specs/frontend/`), and C# production code in `backend-v2/`.
  - **Zero Autonomous Git:** No `git add`, `git commit`, `git push`.

---

## 2. File Manifest & Mutation Strategy

| Action | Path | Target Scope & Optimization Strategy |
|---|---|---|
| `[M]` | `specs/core/system_topology.md` | Purge conversational prose; enforce Tier 0 `<context>` stance; convert layer & plane rules into Dense Invariant Tables; update C4 & 3-Tier Guard Mermaid diagrams; condense CQRS & decorator patterns into Surgical Metasyntax Skeletons ($\le 12$ LOC); delegate Pipeline C to `async_jobs_and_workers.md`. |
| `[M]` | `specs/core/enterprise_security.md` | Purge 75-line `ConnectionHostValidator` concrete class and 70-line rate limiter setup; replace with Affirmative Invariant Tables (ASVS 4.0 / ISO 27001 / Thai PDPA / SLO budgets); introduce Mermaid streaming & SSRF sequence diagrams; author Surgical AST Skeletons for 4-step SSRF validation, constant-time key hash, and safe socket streaming. |
| `[M]` | `specs/core/naming_lexicon.md` | Remove legacy path references; streamline 3-scope lexical verb tables with strict nullability semantics; lock role-based suffix taxonomy; reinforce SSoT delegation bridge to `ubiquitous_glossary.md`. |
| `[M]` | `specs/core/anti_pattern_firewall.md` | Streamline 1,079-line file into a high-density, compiler-grade firewall catalog; normalize all trap headers (`### [TRAP-CAT-NNN]: Title`); enforce unified 3-part micro-diff structure (Definition $\rightarrow$ Mini-Diff $\le 10$ LOC $\rightarrow$ Rationale & Detection Gate); update all reference links to canonical paths. |
| `[M]` | `specs/core/api_wire_contracts.md` | Replace verbose JSON dumps with compact TypeScript / JSON schema contracts; provide Mermaid sequence diagrams for Two-Phase Explicit Concurrency and Idempotency protocols; condense RFC 9457 ProblemDetails Exception-to-HTTP mapping table into the authoritative platform SSoT. |
| `[M]` | `specs/core/ubiquitous_glossary.md` | Review & ensure full Tier 0–Tier 4 compliance; verify Bounded Context boundaries and Thai-English dictionary completeness. |
| `[M]` | `specs/core/architecture_decisions.md` | Verify ADR-01 through ADR-08 formatting; ensure every ADR has explicit context, decision, consequences, and enforcement mechanisms. |
| `[M]` | `specs/core/system_evolution_matrix.md` | Review subsystem reality matrix; ensure crisp refactoring directives for all 8 subsystems to prevent LLM hallucinations. |

---

## 3. Structural Design Contract (5-Tier Cognitive Blueprint)

Every spec in `specs/core/` must strictly adhere to the 5-Tier Cognitive Blueprint model:

```
+-----------------------------------------------------------------------------------+
| TIER 0: <context> Header Card                                                     |
| Role: Normative Target Blueprint (To-Be SSoT). Prohibits As-Is bias.              |
+-----------------------------------------------------------------------------------+
                                         |
                                         v
+-----------------------------------------------------------------------------------+
| TIER 1: Affirmative Invariants Matrix                                             |
| Dense Markdown Tables using RFC 2119 keywords (MUST, SHALL, MUST NOT).           |
| High token-density with trailing <Why: ...> causal anchors. Zero prose fluff.     |
+-----------------------------------------------------------------------------------+
                                         |
                                         v
+-----------------------------------------------------------------------------------+
| TIER 2: Dynamics & Boundary Protocols                                             |
| Mermaid Sequence & Flowchart Diagrams (<= 10 nodes, single direction).            |
| Visualizes cross-boundary data flow, fail-closed perimeters, state transitions.   |
+-----------------------------------------------------------------------------------+
                                         |
                                         v
+-----------------------------------------------------------------------------------+
| TIER 3: Surgical Metasyntax Cadence Skeletons                                    |
| Pure C# 14 / Metasyntax skeletons (<= 12-15 LOC) showing ARCHITECTURAL SEAMS.    |
| Uses metasyntax placeholders ({Aggregate}, {Verb}) for generic cadences,         |
| or canonical types for platform engines. NO PLUMBING, NO CONCRETE CLASS DUMPS.    |
+-----------------------------------------------------------------------------------+
                                         |
                                         v
+-----------------------------------------------------------------------------------+
| TIER 4: Anti-Pattern Firewall & Traps                                             |
| Globally unique [TRAP-*] IDs with unified 2-3 line mini-diffs (- Bad / + Good).  |
| Concrete automated detection mechanisms (NetArchTest, Roslyn, Semgrep).           |
+-----------------------------------------------------------------------------------+
```

---

## 4. Step-by-Step Tactical Execution Tasks

### Task 1: Optimize `specs/core/system_topology.md`
- **File**: `specs/core/system_topology.md`
- **Actions**:
  1. Update `<context>` card with explicit `Role: Normative Target Blueprint (To-Be SSoT)`.
  2. Condense Section 1.1 (Personas, Planes, Tiers) into dense invariant tables with RFC 2119 keywords.
  3. Keep and optimize Mermaid diagrams: C4 Container Topology, 3-Tier Defense-in-Depth Guard model, Execution Pipelines A, B, C.
  4. Ensure Pipeline C explicitly delegates queue mechanics to `../backend/subsystems/async_jobs_and_workers.md`.
  5. Replace concrete class references with metasyntax skeletons ($\le 12$ LOC) for CQRS Vertical Slices and UseCase Decorators.
  6. Standardize Traps (`TRAP-ARCH-001` through `TRAP-ARCH-004`) to the unified mini-diff format.

### Task 2: Optimize `specs/core/enterprise_security.md`
- **File**: `specs/core/enterprise_security.md`
- **Actions**:
  1. Update `<context>` card with `Role: Normative Target Blueprint (To-Be SSoT)`.
  2. Maintain dense tables for Security Invariants, Attack Surface Controls, Compliance (ASVS 4.0 / ISO 27001 / Thai PDPA), and SLOs.
  3. Replace the 75-line `ConnectionHostValidator` concrete class dump with:
     - An Invariant Rule Table (Port allowlist, DNS timeout, IPv4-mapped IPv6 normalization, Denied CIDRs, Tenant Allowed CIDRs).
     - A concise Surgical AST Skeleton ($\le 15$ LOC) showing the 4-step validation cadence (`// STEP 1..4`).
  4. Replace the 70-line rate limiter pseudo-code with a dense configuration matrix (Partition Key, Permit Limit, Queue Limit, Window).
  5. Author Surgical AST Skeletons for Constant-Time API Key Hash verification and Safe Artifact Socket Streaming.
  6. Format `TRAP-SEC-001` through `TRAP-SEC-005` into concise micro-diffs.

### Task 3: Streamline `specs/core/naming_lexicon.md`
- **File**: `specs/core/naming_lexicon.md`
- **Actions**:
  1. Verify `<context>` card and SSoT delegation bridge to `ubiquitous_glossary.md`.
  2. Ensure the 3-scope verb tables (UseCase, Repository, Domain) are dense, unambiguous, and enforce nullability contracts (`Get` throws vs `FindBy...Async` returns `T?`).
  3. Verify route naming grammar, custom methods (`:verb`), and PostgreSQL constraint naming tables (`pk_`, `fk_`, `ix_`, `uq_`, `ck_`).
  4. Standardize `TRAP-NAME-001` through `TRAP-NAME-005` with clean micro-diffs.

### Task 4: Transform `specs/core/anti_pattern_firewall.md`
- **File**: `specs/core/anti_pattern_firewall.md`
- **Actions**:
  1. Update `<context>` card to declare itself as the Master Anti-Pattern SSoT.
  2. Verify the Master Firewall Quick Reference Table (covering all 26+ traps across Async, EF, Memory, Rendering, Leakage, Time, Domain, Exception, Audit, Outbox, SSRF, Batch, Concurrency, Concurrency Token, Versioning, Wrapper, Tenant, Frontend).
  3. Standardize every trap header to `### [TRAP-{CAT}-{NNN}]: {Descriptive Title} ({Severity})`.
  4. Ensure each trap has a concise unified mini-diff (`-` forbidden / `+` mandatory, $\le 10$ LOC) and an explicit *Rationale* with automated CI detection tool.
  5. Purge verbose conversational commentary.

### Task 5: Optimize `specs/core/api_wire_contracts.md`
- **File**: `specs/core/api_wire_contracts.md`
- **Actions**:
  1. Update `<context>` card with `Role: Normative Target Blueprint (To-Be SSoT)`.
  2. Keep dense tables for HTTP Verbs, Status Codes, and Scalar Wire Types (Decimal stringification, ISO 8601 UTC).
  3. Add/verify Mermaid sequence diagrams for Two-Phase Explicit Concurrency and Idempotency key evaluation.
  4. Maintain the RFC 9457 `ProblemDetails` exception catalogue table as the single platform SSoT for HTTP error codes.
  5. Condense contract blueprints (`ApiResponse<T>`, `PagedApiResponse<T>`) into clean schema stubs without bloated repetitive JSON.
  6. Standardize `TRAP-CONTRACT-001` through `TRAP-CONTRACT-013`.

### Task 6: Audit & Synchronize Anchor Specs
- **Files**: `ubiquitous_glossary.md`, `architecture_decisions.md`, `system_evolution_matrix.md`
- **Actions**:
  1. Confirm all 3 net-new anchor specs follow the same 5-Tier representation standards.
  2. Verify cross-references between the 8 core specs are 100% mutual and non-overlapping.

### Task 7: Automated Verification & CI Gate Run
- **Actions**:
  1. Run `python scratch/audit_specs.py` to ensure zero broken relative links and zero category mismatches.
  2. Run `powershell -ExecutionPolicy Bypass -File smk-doc-server/tools/ci/check-specs.ps1` to guarantee zero broken links and zero retired legacy symbols.
  3. Run `python scratch/validate_context_cards.py` to verify all 20 `<context>` cards remain compliant.
  4. Run `git -C smk-doc-server status -s` to confirm zero changes in `backend-v2/` code.

---

## 5. Concrete Verification & Acceptance Criteria
- [x] All 8 specs in `specs/core/` are converted into 5-Tier Living Architectural Blueprints.
- [x] Zero concrete class dumps (> 20 LOC) in `specs/core/` (all replaced with Dense Invariant Tables or Surgical AST Skeletons $\le 12–15$ LOC).
- [x] Zero conversational prose, historical logs, or As-Is template confusion in `specs/core/`.
- [x] All trap headers in `anti_pattern_firewall.md` use canonical format `### [TRAP-*]: ...`.
- [x] `tools/ci/check-specs.ps1` returns exit code 0 (`ALL_LINKS_VALID`).
- [x] `git status` shows modifications strictly in `specs/core/` and artifact logs. Zero touch to `backend-v2/`.
