# 09 — Testing Strategy, Document Verification, Testcontainers RLS & CI Quality Gates

<context_scope>
DocumentId: 09-testing-quality
Role: Authoritative SSoT for the 4-tier testing pyramid, xUnit/NSubstitute/FakeTimeProvider unit testing conventions, Test Data Builders, deterministic multi-format document verification (HTML/DOCX/XLSX/PDF), Testcontainers PostgreSQL 17 RLS & concurrency integration tests, coverage thresholds, and CI quality gate execution order.
PriorityOrder:
  1_UniversalStandard: 4-Tier Testing Pyramid, deterministic unit test isolation, naming (`Method_Scenario_ExpectedResult`), AAA structure, and Test Data Builder patterns (Sections 1 & 2).
  2_SystemAndToolingStandard: Testcontainers PostgreSQL 17 + Respawn integration harness, multi-tenant RLS & optimistic concurrency test suites, and tiered coverage & CI pipeline gates (Sections 4 & 5).
  3_DomainWorkflowApplication: Deterministic multi-engine document output verification (Scriban, OpenXMLValidator, ClosedXML, PdfPig inspection) and AI testing guardrails (Sections 3 & 6).
DoNotDuplicateHere:
  - NetArchTest C# assertion code -> see `01-architecture.md` (Section 5)
  - Compile-time Roslyn analyzer, BannedSymbols.txt & approved library catalog -> see `05-coding-standard.md` (Section 1)
</context_scope>

---

## 1. The 4-Tier Testing Pyramid & Project Topology

<testing_pyramid_and_topology>
TestingPhilosophy:
  CoreRule: "Verify business invariants and data-binding logic in fast, zero-I/O Unit Tests (`< 5ms`), enforce architectural and OpenAPI boundaries in Contract Tests, and verify PostgreSQL 17 RLS, `SKIP LOCKED`, and transactions against real containers in Integration Tests."
  StrictlyBannedTestProviders: "`Microsoft.EntityFrameworkCore.InMemory` and `SQLite In-Memory` are **BANNED**. They silently ignore PostgreSQL 17 `FORCE ROW LEVEL SECURITY`, `FOR UPDATE SKIP LOCKED`, `jsonb` queries, and `23505` unique constraint violations."

| Pyramid Tier | Test Project & Folder | Scope & Dependencies | Execution Speed Target |
|---|---|---|---|
| **Tier 1: Pure Unit Tests (~75%)** | `tests/SmkDoc.Tests/Unit/{Module}/` | Domain Aggregates, Value Objects, FluentValidation Validators, `IDataBindingEngine` filters (`sum`, `baht_text`, Two-Stage variable rules), and Command Handlers (ports mocked via `NSubstitute` + `FakeTimeProvider`). **Zero DB / Network / File I/O.** | `< 5 ms` per test (`< 10s` full suite) |
| **Tier 2: Architecture & OpenAPI Contract Tests (~10%)** | `tests/SmkDoc.Tests/Architecture/`<br>`tests/SmkDoc.Tests/Contracts/` | `NetArchTest.Rules` layer/dependency/sealing gates (`01-architecture.md §5`) + OpenAPI 3.1 schema parity (`ApiResponse<T>`, `ProblemDetails`, required headers). | `< 3 seconds` total |
| **Tier 3: In-Memory Engine Format Tests (~10%)** | `tests/SmkDoc.Tests/Rendering/` | `HtmlRenderEngine` (Scriban AST), `DocxRenderEngine` (`OpenXmlValidator`), and `XlsxRenderEngine` (`ClosedXML` workbook evaluation) over `HybridSpoolStream`. | `< 50 ms` per test |
| **Tier 4: Container Integration Tests (~5%)** | `tests/SmkDoc.IntegrationTests/{Module}/` | Real **PostgreSQL 17** (`Testcontainers.PostgreSql` + `Respawn`) verifying 5-layer RLS isolation (`smk_app` role), `UnitOfWork` `409`/`412` races, `IdempotencyBehavior`, `SKIP LOCKED` job claiming, and end-to-end API slices via `WebApplicationFactory<Program>`. | `< 150 ms` per test (shared container fixture) |
</testing_pyramid_and_topology>

---

## 2. Unit Testing Standards: Naming, AAA, `NSubstitute`, `FakeTimeProvider` & Builders

<unit_testing_standards>

### 2.1 Approved Testing Stack & Naming Convention
- **Framework & Libraries:** `xUnit v2/v3`, `NSubstitute` (for mocking cross-layer Port interfaces **only**; never mock Domain Entities or Value Objects), `Microsoft.Extensions.TimeProvider.Testing` (`FakeTimeProvider`), and standard xUnit / Fluent assertions.
- **Test Method Naming Standard:** `{UnitOrMethod}_{ScenarioOrCondition}_{ExpectedOutcome}`
  - Examples:
    - `PublishVersion_WhenPreviousVersionIsPublished_ArchivesPreviousAndUpdatesPublishedVersionNumber`
    - `Create_WhenSlugContainsUppercaseAndSpaces_NormalizesToLowercaseKebabCase`
    - `Handle_WhenExpectedVersionDrifted_ThrowsConcurrencyVersionMismatchException`
- **Structure (Strict AAA):** Separate every test into `// Arrange`, `// Act`, and `// Assert` blocks with a single logical Act operation. Parameterize boundary variations using `[Theory]` + `[InlineData(...)]`.

### 2.2 Test Data Builders (`tests/SmkDoc.Tests/Common/Builders/`)
To isolate tests from constructor/factory signature changes, construct complex Domain Aggregates in tests using fluent `*Builder` classes (never in production `src/` per `02-design-patterns.md` Section 4):

```csharp
// Canonical Unit Test using Test Data Builder + FakeTimeProvider (Zero I/O, < 1ms)
[Fact]
public void PublishVersion_WhenPreviousVersionIsPublished_ArchivesPreviousAndUpdatesPublishedVersionNumber()
{
    // Arrange
    var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
    var template = new TemplateBuilder()
        .WithPublishedVersion(versionNumber: 1)
        .WithDraftVersion(versionNumber: 2)
        .Build();
    var initialConcurrencyVersion = template.Version;

    // Act
    template.PublishVersion(versionNumber: 2, expectedVersion: initialConcurrencyVersion, fakeTime.GetUtcNow());

    // Assert
    Assert.Equal(2, template.PublishedVersionNumber);
    Assert.Equal(initialConcurrencyVersion + 1, template.Version);
    Assert.Equal(TemplateVersionStatus.Archived, template.Versions.Single(v => v.VersionNumber == 1).Status);
    Assert.Equal(TemplateVersionStatus.Published, template.Versions.Single(v => v.VersionNumber == 2).Status);
    Assert.Contains(template.DomainEvents, e => e is TemplatePublishedDomainEvent { VersionNumber: 2 });
}
```

### 2.3 Right-Sized Unit Testing & Anti-Test-Bloat Rules
To prevent LLM test bloat, redundant combinatorial tests, and brittle mock choreography:
1. **Handler Test Cardinality Ceiling (`3–5` High-Value Scenarios Max per Handler):**
   - Limit `{Command}HandlerTests` to: **(1)** Happy-path state mutation & output DTO assertion, **(2)** Primary business conflict / not-found / concurrency guard (`404`/`409`/`412`), and **(3)** Compensating action on failure (e.g., MinIO orphan delete when `unitOfWork.CommitAsync` throws).
2. **Test Each Invariant at Its Owning Layer Only (Zero Cross-Layer Duplication):**
   - Value Object format/regex rules (`TemplateSlug`, `EmailAddress`) are tested **once** in `{ValueObject}Tests`.
   - `FluentValidation` request rules are tested **once** in `{Command}ValidatorTests`.
   - **NEVER** re-test Value Object regex permutations or FluentValidation field permutations inside `{Command}HandlerTests`.
3. **Consolidate Boundary Permutations into `[Theory]`:**
   - Never write separate `[Fact]` methods for `null`, `""`, `"   "`, or boundary length strings. Group all invalid scalar variations into a single `[Theory]` with `[InlineData(...)]`.
4. **No Unit Tests for Thin Pass-Through Layers:**
   - Do **NOT** write unit tests for 3-line Controllers (`Pattern P1`) or 1-line pass-through Query Handlers (`Pattern A2`); they are verified by Tier 2 OpenAPI Contract Tests and Tier 4 ReadModel Integration Tests.
5. **Assert State & Outcomes Over Mock Choreography:**
   - Assert on returned DTOs, mutated Aggregate properties, and emitted `DomainEvents`. Use `.Received(1)` mock verification strictly on outward state-mutating ports (`unitOfWork.CommitAsync`, `storagePort.UploadAsync`/`DeleteAsync`), never on read-only query setups.
</unit_testing_standards>

---

## 3. Document Engine & Multi-Format Verification Standards

<document_engine_verification_standards>
# Deterministic structural assertions replacing flaky visual pixel-diff snapshots for report generation engines.

| Engine / Capability | Mandatory Verification Technique in `SmkDoc.Tests/Rendering/` | Required Assertions |
|---|---|---|
| **1. `IDataBindingEngine` & Two-Stage Variables (`08 §5.1`)** | Unit-test variable resolution against JSON Schema Draft 2020-12 (`JsonSchema.Net`) fixtures. | - Undeclared template tag `{{ customer.citty }}` rejected at publish audit (`UNDECLARED_TEMPLATE_VARIABLE`).<br>- Missing `required` field throws `DomainValidationException` (`SCHEMA_VALIDATION_FAILED`) with exact RFC 6901 JSON Pointer.<br>- Optional `null` or omitted field coalesces to schema `"default"`, pipe filter `\| default: "-"`, or `""` without throwing. |
| **2. Universal Filters & Thai Localization (`08 §5.2 & §5.3`)** | `[Theory]` unit tests covering edge values (`0m`, negative decimals, satang rounding, leap years, decomposed Thai strings). | - Decomposed Thai string (`"คำ"` as `\u0E04\u0E4D\u0E32`) normalizes to Unicode `NFC` (`\u0E04\u0E33`).<br>- `baht_text(1250.50m)` $\rightarrow$ `"หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์"`, `baht_text(100.00m)` $\rightarrow$ `"หนึ่งร้อยบาทถ้วน"`.<br>- `sum`, `avg`, `min`, `max`, `count` preserve exact `decimal` precision.<br>- `qrcode` (`QRCoder`) and `barcode` (`ZXing.Net`) emit valid inline SVG / PNG data URIs with zero GDI+ calls. |
| **3. Word `DocxRenderEngine` (`OpenXML`)** | Render into a `HybridSpoolStream`, reopen with `WordprocessingDocument.Open(stream, isEditable: false)`, and run `new OpenXmlValidator(FileFormatVersions.Office2019).Validate(doc)`. | - `OpenXmlValidator` returns **0 validation errors** (guarantees MS Word / LibreOffice opens the file without corruption warnings).<br>- Zero unresolved `{{ ... }}` placeholders remain in `MainDocumentPart`, headers, or footers.<br>- Dynamic table repeat loops produce exact expected `<w:tr>` row count. |
| **4. Excel `XlsxRenderEngine` (`ClosedXML`)** | Render into a `HybridSpoolStream` and inspect via `using var wb = new XLWorkbook(stream);`. | - Dynamic range rows match input item count.<br>- Summary cells contain valid formulas/values and preserve numeric/currency cell data types (never stringified numbers). |
| **5. PDF & Office-to-PDF (`Gotenberg` + `PdfPig`)** | Integration smoke test verifying rendered PDF stream using `UglyToad.PdfPig.PdfDocument.Open(stream)`. | - Stream starts with `%PDF-1.` magic bytes, `FileSizeBytes > 0`, and valid 64-char `Sha256Hex`.<br>- `PdfDocument` page count and page dimensions match `RenderProfile` (`A4`, `Landscape`), and extracted page text contains expected UTF-8 / Thai NFC strings. |
</document_engine_verification_standards>

---

## 4. Testcontainers Integration, RLS Security & Concurrency Testing

<integration_and_rls_testing_standards>
ContainerFixtureArchitecture:
  SharedDatabaseFixture: "Use a single `PostgreSqlContainer` (`postgres:17-alpine`) per xUnit `[CollectionDefinition(\"PostgresIntegration\")]`, applying EF Core migrations once at startup and resetting tables between tests in `< 15ms` via `Respawn.Respawner`."
  NonSuperuserRlsEnforcement: "The integration test `AppDbContext` and Dapper connections MUST authenticate as the application role `smk_app` (`NOSUPERUSER NOBYPASSRLS`)—never as the `postgres` superuser (which bypasses PostgreSQL Row-Level Security!)."

### Mandatory Integration Test Suites (`SmkDoc.IntegrationTests`)
| Test Suite | Architectural Invariant Verified | Pass Criteria |
|---|---|---|
| **`RlsTenantIsolationTests`** | 5-Layer Multi-Tenant RLS Isolation & Connection Pool Reset (`03-system-design.md §3.2`). | 1. Insert entities under `TenantA`.<br>2. Switch scope to `TenantB` and verify both EF `ITemplateReadModel` and raw Dapper queries return `0` rows.<br>3. Verify `FindByIdAsync(tenantATemplateId)` under `TenantB` returns `null` $\rightarrow$ `404 Not Found` (never `403`).<br>4. Return connection to Npgsql pool, open new connection without ambient tenant, and verify `current_setting('app.current_tenant_id', true)` is empty (`""`). |
| **`OptimisticConcurrencyTests`** | Two-Phase Optimistic Concurrency & Version Switch Safety (`03 §6.2` & `08 §2.2`). | 1. Concurrent updates with stale `ExpectedVersion` throw `412 Precondition Failed` (`PRECONDITION_FAILED`).<br>2. Publishing `Version 2` then rolling back to `Version 1` updates `Template.PublishedVersionNumber` and `TemplateVersion.Status` cleanly in a single `CommitAsync` without `23505` constraint failures. |
| **`IdempotencyBehaviorTests`** | Atomic Application-Layer Idempotency (`03-system-design.md §6.1`). | 1. Identical retry with same `(TenantId, CredentialId, IdempotencyKey, PayloadFingerprint)` replays stored DTO without re-invoking the handler.<br>2. Same key with modified payload throws `422 IDEMPOTENCY_KEY_REUSED`.<br>3. Concurrent in-flight request with same key throws `409 IDEMPOTENCY_IN_PROGRESS`. |
| **`DocumentJobQueueAndPartialFailureTests`** | `FOR UPDATE SKIP LOCKED` Leasing & Batch `PartiallySucceeded` (`03 §7` & `08 §4`). | 1. Two concurrent workers claiming jobs never claim the same `DocumentJobId`.<br>2. Expired lease (`lease_expires_at < NOW()`) is reclaimed automatically.<br>3. A 3-item batch with 2 valid items and 1 schema-invalid item finishes as `PartiallySucceeded`, persists `manifest.json` inside `archive.zip`, and `POST :retry` re-queues only the 1 failed item. |
</integration_and_rls_testing_standards>

---

## 5. Coverage Thresholds, Automated Firewalls & CI Quality Gates

<coverage_and_ci_quality_gates>

### 5.1 Pragmatic Coverage Targets & Explicit Exclusions (Zero Vanity Tests)
| Assembly / Scope | Minimum Coverage Gate | Rationale & Focus |
|---|---|---|
| **`SmkDoc.Domain`** | **$\ge 90\%$ Line & Branch Coverage** | 100% pure in-memory business rules, state transitions, and Value Object normalizations. |
| **`SmkDoc.Application`** | **$\ge 85\%$ Line Coverage** | Command/Query Handlers, FluentValidation rules, Pipeline Behaviors, and Data-Binding logic. |
| **`SmkDoc.Infrastructure` & `SmkDoc.Api`** | **$\ge 75\%$ Line Coverage** (via Tier 3 & Tier 4 tests) | Verified through engine structural tests and Testcontainers PostgreSQL integration tests. |
| **Explicitly Excluded (`[ExcludeFromCodeCoverage]`)** | **0% Required (Do NOT write unit tests for these)** | Pure DTO/Request/Response `record` declarations, EF Core `Migrations/`, `Program.cs` / DI wiring extensions, and compiler-generated `[LoggerMessage]` / `[GeneratedRegex]` partial methods. |

### 5.2 Automated Compiler & Architecture Firewalls (`BannedSymbols.txt` & `CleanArchitectureTests`)
To prevent LLM drift without relying on manual review, two machine-enforced firewalls run on every build and test cycle:

#### A. Canonical `BannedSymbols.txt` Blueprint (`Microsoft.CodeAnalysis.BannedApiAnalyzers`)
Place at `backend-v2/BannedSymbols.txt` and reference via `<AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.txt" />` in `Directory.Build.props`:

```text
P:System.DateTime.Now;Use injected TimeProvider.GetUtcNow() instead (05-coding-standard.md §2.1).
P:System.DateTime.UtcNow;Use injected TimeProvider.GetUtcNow() instead (05-coding-standard.md §2.1).
P:System.DateTimeOffset.Now;Use injected TimeProvider.GetUtcNow() instead (05-coding-standard.md §2.1).
P:System.DateTimeOffset.UtcNow;Use injected TimeProvider.GetUtcNow() instead (05-coding-standard.md §2.1).
M:System.IO.MemoryStream.ToArray;Banned LOH allocation: stream via HybridSpoolStream and CopyToAsync (05-coding-standard.md §8).
M:System.IO.File.ReadAllBytes(System.String);Banned LOH allocation: use async FileStream streaming (05-coding-standard.md §8).
M:System.IO.File.ReadAllBytesAsync(System.String,System.Threading.CancellationToken);Banned LOH allocation: use async FileStream streaming (05-coding-standard.md §8).
P:System.Threading.Tasks.Task`1.Result;Banned sync-over-async: use await (05-coding-standard.md §4).
M:System.Threading.Tasks.Task.Wait;Banned sync-over-async: use await (05-coding-standard.md §4).
M:System.Threading.Thread.Sleep(System.Int32);Banned thread blocking: use Task.Delay with TimeProvider (05-coding-standard.md §4).
M:Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade.EnsureCreated;Banned: use EF Core migrations (05-coding-standard.md §7).
M:Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.FromSqlRaw``1(Microsoft.EntityFrameworkCore.DbSet{``0},System.String,System.Object[]);Banned SQL injection risk: use FromSqlInterpolated or Dapper parameters (05-coding-standard.md §8).
N:Newtonsoft.Json;Banned: use System.Text.Json exclusively (05-coding-standard.md §6).
N:System.Drawing;Banned on Linux containers (libgdiplus): use QRCoder SvgQRCode/PngByteQRCode or ZXing.Net SVG (05-coding-standard.md §1.2).
```

#### B. The 11-Rule Automated Architecture & Convention Firewall (`SmkDoc.Tests/Architecture/`)
Extends the 6 layer/DI assertions in `01-architecture.md §5` with 5 reflection firewalls enforcing `05`, `06`, and `08` in `< 1s`:

| Rule # | Automated Firewall Assertion | Enforced SSoT Rule |
|---|---|---|
| **1–4** | Inward layer dependencies (`Domain` $\leftarrow$ `Application` $\leftarrow$ `Infrastructure` $\leftarrow$ `Api`/`Worker`) & zero persistence SDKs in `Domain`/`Application`. | `01-architecture.md §1 & §5` |
| **5** | All `ControllerBase` subclasses are `sealed` and inject **only** `ISender` (`1` constructor parameter). | `01-architecture.md §2 & §5` |
| **6** | All `IRequestHandler<,>` classes are `sealed`, inject $\le 5$ dependencies, and never inject `ISender`. | `01-architecture.md §2 & §5` |
| **7** | **Domain Encapsulation Firewall:** 100% of properties on `BaseEntity<>` / `AggregateRoot<>` subclasses have non-public setters (`SetMethod is null or !IsPublic`). | `02-design-patterns.md Pattern D3` |
| **8** | **Stereotype Suffix Firewall:** Zero types/interfaces in `Domain` or `Application` end with banned suffixes (`*Service`, `*Manager`, `*Helper`, `*Util`, `*Utils`, `*Queries`, `*Wrapper`). | `06-conventions.md §1.2` |
| **9** | **Zero Retired Legacy Terms Firewall:** Zero types, interfaces, or namespaces contain retired legacy identifiers (`Company`, `Project`, `BreakGlass`, `TemplateDraft`). | `07-anti-patterns.md AP-AI-01` & `08 §1.1` |
| **10** | **Zero-`byte[]` Streaming Port Firewall:** Zero methods on `IRenderEngine`, `IPdfRenderer`, `IStoragePort`, or `IDocumentSynthesizer` accept or return `byte[]`. | `ADR-0005` & `05-coding-standard.md §8` |
| **11** | **Controller Security Policy Firewall:** Every `ControllerBase` subclass declares `[Authorize(Policy = ...)]` (except explicitly `[AllowAnonymous]` login/health endpoints). | `03-system-design.md §3.1` & `05 §8` |

### 5.3 Sequential CI/CD Quality Gate Pipeline
Every pull request and refactoring slice must pass these 4 deterministic commands in order:
1. **Gate 1 — Compile & Static Analysis (`05-coding-standard.md §1` + `BannedSymbols.txt`):**
   `dotnet build backend-v2/SmkDoc.sln -c Release --no-incremental -warnaserror`
2. **Gate 2 — Fast Unit, Rendering Engine & 11-Rule Architecture/Contract Tests (`< 15s`):**
   `dotnet test backend-v2/tests/SmkDoc.Tests/SmkDoc.Tests.csproj -c Release --no-build`
3. **Gate 3 — Testcontainers PostgreSQL 17 RLS & Integration Suite:**
   `dotnet test backend-v2/tests/SmkDoc.IntegrationTests/SmkDoc.IntegrationTests.csproj -c Release --no-build`
4. **Gate 4 — Security & Vulnerability Audit:**
   `dotnet list backend-v2/SmkDoc.sln package --vulnerable --include-transitive`
</coverage_and_ci_quality_gates>

---

## 6. AI Testing Guardrails

<ai_testing_guardrails>
# Explicit guardrails reinforcing Sections 1–5 against common LLM test-authoring anti-patterns.

Trap1_UsingEfCoreInMemoryOrSqliteForDatabaseTests:
  Symptom: "Adding `Microsoft.EntityFrameworkCore.InMemory` or `UseSqlite(\"DataSource=:memory:\")` to test repositories, read models, or RLS isolation."
  WhyBad: "Bypasses PostgreSQL 17 Row-Level Security (`FORCE RLS`), `FOR UPDATE SKIP LOCKED`, `jsonb` queries, and unique constraints, creating false-positive tests (violates Section 1)."
  Guardrail: "Use pure in-memory Unit Tests (`NSubstitute`) for Handler orchestration, and use `Testcontainers.PostgreSql` (`postgres:17-alpine`) for all database, RLS, and repository tests."

Trap2_TestingRlsAsPostgresSuperuser:
  Symptom: "Running `RlsTenantIsolationTests` using the default `postgres` container superuser credentials."
  WhyBad: "PostgreSQL superusers bypass Row-Level Security by default (`BYPASSRLS`), causing RLS tests to pass only when EF Query Filters work while masking broken SQL RLS policies (violates Section 4)."
  Guardrail: "Execute all integration test queries under the non-superuser `smk_app` role (`NOSUPERUSER NOBYPASSRLS`) with `FORCE ROW LEVEL SECURITY` enabled on every tenant table."

Trap3_MockingDomainEntitiesOrValueObjects:
  Symptom: "Calling `Substitute.For<Template>()` or making Domain Entity methods `virtual` just to mock them in a Handler test."
  WhyBad: "Corrupts the sealed Rich Domain Model (`05-coding-standard.md §2.1`) and tests mock setups instead of real domain invariants (violates Section 2.1)."
  Guardrail: "Never mock Domain Entities or Value Objects. Construct real domain instances using Test Data Builders (`new TemplateBuilder().Build()`) and mock strictly outward Port interfaces (`ITemplateRepository`, `IStoragePort`, `IUnitOfWork`)."

Trap4_UsingDateTimeUtcNowOrTaskDelayInUnitTests:
  Symptom: "Using `DateTimeOffset.UtcNow` or `await Task.Delay(2000)` to test token expiration, lease timeouts, or timestamps."
  WhyBad: "Makes unit tests slow and non-deterministic (flaky on loaded CI runners) (violates Section 2.1)."
  Guardrail: "Inject `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) and advance virtual time instantaneously via `fakeTime.Advance(TimeSpan.FromMinutes(31))`."

Trap5_WritingVanityTestsForDtosOrPrivateMethods:
  Symptom: "Writing unit tests that construct a `TemplateDto` and assert its properties, or using `BindingFlags.NonPublic` reflection to invoke private helper methods."
  WhyBad: "Bloats test maintenance cost with zero defect-detection value and couples tests to internal implementation details (violates Section 5.1)."
  Guardrail: "Test observable behavior exclusively through public Domain methods, public Application Handlers, and public Engine interfaces."

Trap6_WeakeningAssertionsOrSkippingFailingTests:
  Symptom: "Adding `[Fact(Skip = \"...\")]`, commenting out a failing `Assert`, or adding an exception allow-list in `ArchitectureDependencyTests`."
  WhyBad: "Silently hides regressions and violates automated governance (`07-anti-patterns.md AP-AI-03`)."
  Guardrail: "Fix the production defect or update the test fixture via its `*Builder` when a legitimate contract intentionally changes—never skip or weaken quality gates."
</ai_testing_guardrails>
