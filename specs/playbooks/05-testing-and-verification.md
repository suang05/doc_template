# Playbook 05 — Testing Strategy, Engine Verification, Testcontainers & CI Gates

<scope>
DocumentId: playbook-05-testing-and-verification
Role: Authoritative execution guide for the 4-tier testing pyramid, right-sized unit testing, deterministic document verification, Testcontainers PG 17 RLS + Redis + MinIO suites, 18-Rule Architecture Firewall, and sequential CI gates.
CompanionContracts: `../contracts/forbidden-shortcuts.md`
</scope>

---

## 1. The 4-Tier Testing Pyramid & Banned Providers

- **Strictly Banned:** `Microsoft.EntityFrameworkCore.InMemory` and `SQLite In-Memory` (they ignore PG 17 `FORCE RLS`, `SKIP LOCKED`, `jsonb`, and `23505` constraints).

| Tier | Project & Folder | Scope & Speed Target |
|---|---|---|
| **Tier 1: Pure Unit (~75%)** | `tests/SmkDoc.Tests/Unit/{Module}/` | Aggregates, VOs, Validators, `IDataBindingEngine`, Command Handlers (Ports mocked via `NSubstitute` + `FakeTimeProvider`). Zero I/O; `< 5 ms`/test. |
| **Tier 2: Arch & Contract (~10%)** | `tests/SmkDoc.Tests/Architecture/`, `Contracts/` | 18-Rule `ArchitectureFirewallTests` (`NetArchTest.Rules`) + OpenAPI 3.1 contract parity (`ApiResponse<T>`, RFC 9457, `Tenant-Id`, `Idempotency-Key`, `If-Match`, binary MIME). `< 3s` total. |
| **Tier 3: Engine Format (~10%)** | `tests/SmkDoc.Tests/Rendering/` | `HtmlRenderEngine`, `DocxRenderEngine` (`OpenXmlValidator`), `XlsxRenderEngine` (`ClosedXML`) over `HybridSpoolStream`. `< 50 ms`/test. |
| **Tier 4: Container Integration (~5%)** | `tests/SmkDoc.IntegrationTests/{Module}/` | Shared `Testcontainers.PostgreSql` (`postgres:17-alpine`) + `Redis 7` + `MinIO` + `Respawn` under `smk_app` (`NOBYPASSRLS`) + `WebApplicationFactory<Program>`. `< 150 ms`/test. |

---

## 2. Locked Testing Stack, Builders & Right-Sized Rules

- **Single Locked Stack:** `xUnit` + **`xUnit Assert` (`Assert.*` ONLY — single assertion library, zero commercial license risk)** + `NSubstitute` (mock cross-layer Ports ONLY; never mock Domain Entities/VOs) + `FakeTimeProvider` + Fluent `*Builder` classes strictly in `tests/SmkDoc.Tests/Common/Builders/`.
- **Naming:** `{Method}_{Scenario}_{ExpectedOutcome}` with `[Theory]` + `[InlineData(...)]` for scalar boundary variations.
- **Right-Sized Anti-Test-Bloat Rules:**
  1. **Handler Ceiling (`3-5` Scenarios Max):** Happy path + DTO, primary guard (`404`/`409`/`412`), and failure compensation (e.g., MinIO orphan delete on commit throw).
  2. **Test Invariants at Owning Layer Only:** Never re-test VO regexes or FluentValidation field checks inside Handler tests.
  3. **Zero Vanity Tests:** Never write unit tests for 3-line Controllers, 1-line pass-through Query Handlers, pure DTO records, or private methods via reflection.
  4. **Assert Outcomes Over Mock Choreography:** Assert returned DTOs, entity state, and emitted `DomainEvents`; use `.Received(1)` strictly on state-mutating outward ports (`unitOfWork.CommitAsync`, `storagePort.UploadAsync`/`DeleteAsync`).

```csharp
[Fact]
public void PublishVersion_WhenPreviousVersionIsPublished_ArchivesPreviousAndUpdatesPointer()
{
    var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
    var template = new TemplateBuilder().WithPublishedVersion(1).WithDraftVersion(2).Build();
    var initialVersion = template.Version;

    template.PublishVersion(2, initialVersion, fakeTime.GetUtcNow());

    Assert.Equal(2, template.PublishedVersionNumber);
    Assert.Equal(initialVersion + 1, template.Version);
    Assert.Equal(TemplateVersionStatus.Archived, template.Versions.Single(v => v.VersionNumber == 1).Status);
    Assert.Contains(template.DomainEvents, e => e is TemplatePublishedDomainEvent { VersionNumber: 2 });
}
```

---

## 3. Deterministic Document Engine Verification (`SmkDoc.Tests/Rendering/`)

| Engine / Capability | Verification Technique & Required Assertions |
|---|---|
| `IDataBindingEngine` | Two-Stage variable tests (`JsonSchema.Net`): undeclared tag fails publish (`UNDECLARED_TEMPLATE_VARIABLE`), missing required throws `422` with RFC 6901 pointer, optional `null` coalesces to default/filter/`""`. |
| Universal Filters & Thai | `[Theory]` tests: decomposed Thai (`\u0E04\u0E4D\u0E32`) -> NFC (`\u0E04\u0E33`), `baht_text(1250.50m)`, `decimal` `sum`/`avg`, inline SVG/PNG `qrcode`/`barcode` with zero GDI+. |
| `DocxRenderEngine` | Reopen `HybridSpoolStream` via `WordprocessingDocument.Open` -> `OpenXmlValidator` returns **0 errors**, zero unresolved `{{ ... }}`, exact `<w:tr>` row counts. |
| `XlsxRenderEngine` | Inspect via `XLWorkbook(stream)` -> exact dynamic row count, valid formulas, numeric/currency cell types preserved (never stringified numbers). |
| PDF & Office-to-PDF | Inspect via `UglyToad.PdfPig.PdfDocument.Open(stream)` -> `%PDF-1.` magic bytes, valid `Sha256Hex`, page count/dimensions match `RenderProfile`, extracted UTF-8/Thai text matches. |

---

## 4. Testcontainers PG 17 Mandatory Integration Suites (`smk_app` Role)

Run migrations once per `[CollectionDefinition("PostgresIntegration")]` as `smk_migrator`; execute ALL test queries as **`smk_app` (`NOSUPERUSER NOBYPASSRLS`)** resetting tables between tests with `Respawn` (`RespawnerOptions { DbAdapter = DbAdapter.Postgres, SchemasToInclude = ["public"] }`):
1. **`RlsTenantIsolationTests`:** TenantB sees `0` rows on EF ReadModel and raw Dapper (`FindByIdAsync` -> `null` -> `404`); `fn_claim_next_document_job` & `fn_resolve_api_key_by_prefix` succeed via `SECURITY DEFINER` while direct cross-tenant `SELECT` returns `0`; `SET LOCAL` wipes cleanly after Tx; `audit_logs` permits `tenant_id IS NULL` insert strictly when `app.is_control_plane = 'true'` (rejects with `42501` otherwise), blocks `UPDATE`/`DELETE` for `smk_app`, and records `SuperAdmin` `CallerIdentity`.
2. **`OptimisticConcurrencyTests`:** Stale `ExpectedVersion` -> `412`; publishing v2 then rolling back to v1 commits cleanly without `23505`.
3. **`IdempotencyBehaviorTests`:** Identical retry replays DTO; modified payload -> `422`; active lock -> `409`; expired `locked_until` + **same** fingerprint reclaims cleanly; expired `locked_until` + **different** fingerprint throws `422 IDEMPOTENCY_KEY_REUSED`; pre-commit exception releases lock immediately.
4. **`DocumentJobQueueAndPartialFailureTests`:** Concurrent workers never claim the same job (`SKIP LOCKED`); expired lease reclaims; 2 valid + 1 invalid item -> `PartiallySucceeded` + `manifest.json` in `archive.zip`; `:retry` re-queues only the 1 failed item.
5. **`RefreshTokenRotationTests`:** Refresh rotates token within `family_id`; replaying a revoked token revokes the entire family and returns `401`.

---

## 5. Coverage, 18-Rule Architecture Firewall & Full-Stack CI Gates

- **Coverage Floors:** `Domain >= 90%` line/branch, `Application >= 85%`, `Infrastructure`/`Api >= 75%`. Apply `[ExcludeFromCodeCoverage]` to pure DTO/Request records, EF `Migrations/`, `Program.cs`/DI extensions, and `[LoggerMessage]`/`[GeneratedRegex]` generated code.
- **18-Rule `ArchitectureFirewallTests` (`SmkDoc.Tests/Architecture/`, zero allow-lists) + Behavioral Verification:**
  1-4: Strict inward layer deps (`Api`/`Worker`/`Migrator` -> `Infra` -> `App` -> `Domain`) & zero ORM/SDK leaks in `Domain`/`Application`.
  5: `SmkDoc.Api` (outside `Program`/`Extensions`) has **zero** dependency on `SmkDoc.Infrastructure` or `SmkDoc.Domain`.
  6: Cross-module isolation (Module A never depends on Module B's `Domain` repository or internal slice types).
  7: Controllers are `sealed`, declare `[Authorize(Policy = ...)]` (unless `[AllowAnonymous]` health/auth), inject `ISender` ONLY, bind only `*Request` contracts (never Application Commands/Queries), and never return `ProblemDetails`.
  8: Handlers are `sealed`, `<= 5` deps, never inject `ISender`; Query Handlers never inject `I*Repository`.
  9: 100% of `Entity<>` / `AggregateRoot<>` properties have non-public setters.
  10: Zero banned suffixes (`*Service`, `*Manager`, `*Helper`, `*Util*`, `*Queries`, `*Wrapper`) in `Domain`/`Application`.
  11: Zero retired legacy identifiers (`Company`, `ProjectId`, `IMustHaveProject`, `BreakGlass`, `TemplateDraft`).
  12: Zero `byte[]` parameters or return types on `IRenderEngine`, `IPdfRenderer`, `IStoragePort`, `IDocumentSynthesizer`.
  13-15: File `<= 300 LOC` & 1 public type/file; zero `DateTime.UtcNow`/`Guid.NewGuid`; Command/Query `Handle() <= 40 LOC`.
  16-18: `CacheKeys` SSoT (zero hardcoded `"smk:"` prefixes outside `RedisOptions`/`CachingServiceExtensions`); `FORCE RLS` EF ReadModels must use `RlsQueryRunner` or explicit transaction; OpenAPI binary media types & `Idempotency-Key`/`[RequestSizeLimit]` parity. Pair static ArchTests with `Tests/Contracts/` schema parity, `WebApplicationFactory<Program>` HTTP boundary tests, and real PG/Redis/MinIO container suites.

```csharp
[Fact]
public void Api_Outside_Composition_Root_Should_Not_Reference_Infrastructure_Or_Domain()
{
    var result = Types.InAssembly(typeof(Program).Assembly)
        .That().DoNotResideInNamespace("SmkDoc.Api.Extensions").And().DoNotHaveName("Program")
        .ShouldNot().HaveDependencyOnAny("SmkDoc.Infrastructure", "SmkDoc.Domain")
        .GetResult();
    Assert.True(result.IsSuccessful, $"Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
}
```

- **Sequential Full-Stack CI Pipeline:**
  1. `dotnet build backend-v2/SmkDocServerV2.slnx -c Release --no-incremental -warnaserror`
  2. `dotnet format backend-v2/SmkDocServerV2.slnx --verify-no-changes --no-restore` + `npm run specs:check` + Semgrep
  3. `dotnet test backend-v2/tests/SmkDoc.Tests/SmkDoc.Tests.csproj -c Release --no-build` + `npm run openapi:check`
  4. `dotnet test backend-v2/tests/SmkDoc.IntegrationTests/SmkDoc.IntegrationTests.csproj -c Release --no-build`
  5. `npm run typecheck:frontend && npm run lint && npm run codegen:check && npm run test:frontend` + `dotnet list backend-v2/SmkDocServerV2.slnx package --vulnerable --include-transitive`
