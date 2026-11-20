# [PATTERN-005]: 05_testing_archetypes.md — Testing Design Patterns & SSoT Test Archetypes

<context>
Category: 01_clean_arch_patterns
Domain: Testing Archetypes, DAMP AAA Cadence & Test Modernization SSoT
SoleResponsibilities:
  - Unit test archetypes using DAMP AAA cadence, SUT factory (`CreateSut()`), and NSubstitute mocking
  - Testing the 3-Tier Guard Model (Archetype A fail-fast `TenantContextNotResolvedException` & Archetype B zero-mock isolation)
  - Integration test harness with Testcontainers (PostgreSQL, MinIO, Redis)
  - Injected `TimeProvider` temporal testing and FluentValidation isolation
  - Test modernization parity (purging obsolete fixtures, prohibiting commented-out `[Fact]` tests)
Target: `SmkDoc.Tests/` and `SmkDoc.IntegrationTests/`
Signal: [ARCH_EVOLUTION_TESTING]
</context>

---

## 1. Level 1: Affirmative Testing Invariants Matrix

### 1.1 The Unified Tenancy & Security Governance Spine in Testing
Testing is partitioned strictly across the 3-Tier Governance Hierarchy, ensuring each tier is verified at its appropriate isolation level without mock bleed or redundant verification:

```mermaid
flowchart TD
    subgraph Macro ["1. Macro Architecture: Zoning Strategy"]
        direction TB
        IntMacro["Integration Test (SmkDocApiFactory / WebApplicationFactory)\n• Control Plane: Verify /api/v1/management/** allows SuperAdmin without tenant\n• Data Plane: Verify /api/v1/** rejects un-tenanted calls (400) & SuperAdmin (403)"]
    end

    subgraph Defense ["2. Defense Strategy: Defense-in-Depth (3-Tier Guard)"]
        direction TB
        TestT1["Tier 1 (Perimeter Test): Middleware / Integration\n• Test ProjectContextMiddleware with missing 'Project-Id' -> 400 (PROJECT_CONTEXT_REQUIRED)\n• Test credential mismatch -> 400 (PROJECT_CONTEXT_MISMATCH)\n• Test non-member project -> 404 (NOT_FOUND) & Zero Standing Access -> 403 (CROSS_TENANT_ACCESS_DENIED)"]
        TestT2["Tier 2 (Application Guard Test): Unit Tests (SmkDoc.Tests)\n• Archetype A: Test var projectId = projectContext.GetRequiredProjectId() fail-fast\n• Archetype B: Test with ZERO context mock (Compile-time purity)"]
        TestT3["Tier 3 (Domain Invariant Test): Pure POCO Tests (SmkDoc.Tests)\n• 100% Real POCOs (Zero Mock): Factory Create, Version increment & Invariants"]
        TestT1 --> TestT2 --> TestT3
    end

    subgraph Tactical ["3. Implementation Pattern: Testing Tactical Patterns"]
        direction TB
        MockA["Archetype A Test Pattern\n• Arrange: _projectContext.GetRequiredProjectId().Returns(_ => throw new TenantContextNotResolvedException())\n• Assert: ThrowAsync<TenantContextNotResolvedException>() & zero DB writes"]
        MockB["Archetype B Test Pattern\n• Arrange: CreateSut() with ZERO ICurrentProjectContext parameter\n• Assert: Verifies ExpectedVersion mismatch -> 412 PreconditionFailedException"]
    end

    IntMacro --> TestT1
    TestT2 --> Tactical
```

* **Tier 1 (Perimeter Guard) Test Strategy**: Verified via `SmkDoc.IntegrationTests` (`SmkDocApiFactory`). Verifies that Data Plane HTTP requests without `Project-Id` header terminate at the gateway with `400 Bad Request` (`PROJECT_CONTEXT_REQUIRED`), header/credential mismatches return `400 Bad Request` (`PROJECT_CONTEXT_MISMATCH`), deactivated projects return `403 Forbidden` (`PROJECT_DEACTIVATED`), and SuperAdmin without Break-Glass grant receives `403 Forbidden` (`CROSS_TENANT_ACCESS_DENIED`).
* **Tier 2 (Application Guard) Test Strategy**: Verified via `SmkDoc.Tests` in isolation.
  * **Archetype A**: Tests verify that an unresolved context throws `TenantContextNotResolvedException` (`TENANT_CONTEXT_NOT_RESOLVED`, `500 Internal Server Error`) fail-fast before any repository or external service calls.
  * **Archetype B**: SUT factory constructor declares ZERO `ICurrentProjectContext` mock. Proves at compile time that the UseCase does not inject or depend on ambient context.
  * **Cross-Tenant Resource Isolation**: Verified via `SmkDoc.IntegrationTests` calling every endpoint as Tenant B against Tenant A resource IDs and asserting `404 Not Found` (`NotFoundException`), proving zero cross-tenant leakage and zero existence enumeration oracle.
* **Tier 3 (Domain Invariant Guard) Test Strategy**: 100% Real POCO tests without mocking (`Substitute.For<Entity>` is strictly prohibited).

### 1.2 Architectural Wiring & Testing Boundaries
| SUT Layer | Inbound Test Arranger | Mocking Policy | Assertion Verification |
|---|---|---|---|
| **Domain Entities** | Real instantiation via `{Aggregate}.Create(...)` | ZERO MOCK (100% Real POCO) | Invariants, State mutations, Equality |
| **Application UseCases** | Positional Command + SSoT `CreateSut()` | NSubstitute for Repos/UoW/Engines | FluentAssertions on DTO, `.Received(1)` on ports |
| **FluentValidation Validators**| Direct instantiation of `*Validator` | ZERO MOCK (100% Real Validator) | `TestValidate()`, `ShouldHaveValidationErrorFor` |
| **Infrastructure Adapters**| In-Memory SQLite / Mock HttpMessageHandler | Mock external network & storage | Streaming fidelity, zero-buffer piping |
| **Api Middleware/Filters** | ActionExecutingContext / HttpContext mock | Direct unit test or WebApplicationFactory | RFC 9457 ProblemDetails, HTTP status codes |
| **Integration Web API** | `SmkDocApiFactory` (`WebApplicationFactory`) | Real Testcontainers Postgres & MinIO | HTTP status, JSON envelopes, Database commits |
| **Architectural Boundaries**| NetArchTest on compiled assemblies | Pure Reflection | Inward layer dependencies, sealed classes |

### 1.3 Affirmative Testing Standards & Invariants
| Testing Architectural Concern | Affirmative Testing Invariant (Positive SSoT Law) | Boundary Vector |
|---|---|---|
| **Class-Scoped SUT Factory** | Every UseCase test class declares private class-scoped mocks and exactly 1 `private TUseCase CreateSut()` factory method. God Fixtures (`*TestFixture`) bundling mocks are prohibited. | Unit Test Isolation |
| **Mocking Technology** | Mocking is standardized exclusively on NSubstitute (`Substitute.For<T>()`, `.Returns()`, `.Received(1)`). Verbose setups (`Moq`) are prohibited. | Mocking Framework |
| **Pure Domain Realism** | Domain entity tests instantiate 100% real POCOs via static `Create(...)` factories or Hybrid `*Builder`. Mocking domain entities is strictly prohibited. | Domain Layer Test |
| **Isolated Validator Tests** | FluentValidation rules are verified in dedicated `*ValidatorTests` using `TestValidate()`. UseCase test suites verify strictly the fail-fast orchestration link (1 test). | Validation Testing |
| **Explicit AAA Arrangement** | Preconditions and stub returns are declared explicitly inside the Arrange phase of each test method. Hidden setups in fixture constructors are prohibited. | Test Readability (DAMP) |
| **Deterministic Time** | Time assertions and clock queries utilize `FakeTimeProvider` initialized directly (`new FakeTimeProvider(FixedUtcNow)`). Prohibit ambient `DateTime.UtcNow`. | Temporal Determinism |
| **Memory Isolation in Unit Tests**| Unit tests (`SmkDoc.Tests`) execute 100% in-memory with zero disk or real network dependencies. Real database and container tests reside in `SmkDoc.IntegrationTests`. | Test Velocity & State |
| **Expressive Assertion Syntax** | Assertions are written exclusively using FluentAssertions (`result.Should().Be(...)`). Primitive assertions (`Assert.True`) are prohibited. | Assertion Semantics |
| **Granular Single-Behavior Specs**| Every test method verifies exactly 1 behavior named via strict 3-phase convention: `Method_WhenCondition_ShouldExpectedResult`. | Specification Design |

---

## 2. Level 2: Core Testing SSoT ASTs & Cognitive Test Engine

### 2.1 Engineering Rationale & Architectural Decisions
* **Why Class-Scoped SSoT `CreateSut()` over God Fixtures:** Prevents mock bleed across unrelated tests, ensuring each test class explicitly documents its dependencies.
* **Why 100% Real POCOs in Domain Tests:** Mocking domain entities tests the mock framework rather than actual business invariants, hiding domain calculation bugs.
* **Why Isolated Validator Tests (`TestValidate()`):** `FluentValidation.TestHelper` tests boundary rules, regex, and message keys in isolation with microsecond execution time. UseCase tests only verify the fail-fast orchestration link.
* **Why Fluent Hybrid Builders (`*Builder` with implicit cast):** Provides clean Object Mother defaults while allowing single-property overrides without verbose constructor calls.
* **Why `FakeTimeProvider` over Ambient Clock:** Guarantees absolute repeatability of time-dependent tests across local developer machines and CI pipelines.
* **Why Testcontainers in Integration Tests:** Executes real PostgreSQL queries and EF Core migrations in isolated throwaway Docker containers, catching true SQL syntax and constraint bugs.

### 2.2 Proactive Test Guards
```yaml
SharedFixtureProhibitionGuard:
  Invariant: "UseCase test classes must use class-scoped mocks and private CreateSut()."
  ActionOnViolation: "Remove shared God Fixture and inline private mocks into test class."

DomainEntityMockGuard:
  Invariant: "Domain entity tests must never use Substitute.For<TAggregate>()."
  ActionOnViolation: "Instantiate 100% real POCOs using static Create(...) or HybridBuilder."

ValidatorDuplicationGuard:
  Invariant: "UseCase tests must not repeat property-level regex/length validations."
  ActionOnViolation: "Move property permutations to *ValidatorTests; retain 1 fail-fast test."

AmbientClockGuard:
  Invariant: "Tests must not query DateTime.UtcNow or DateTime.Now."
  ActionOnViolation: "Inject FakeTimeProvider initialized directly with a fixed UTC instant."

InMemoryBoundaryGuard:
  Invariant: "SmkDoc.Tests must never execute disk I/O or connect to external databases."
  ActionOnViolation: "Relocate disk/database integration tests to SmkDoc.IntegrationTests."
```

### 2.3 Layer Testing Rules Matrix
| Layer | Target Under Test | Mocking Rule | Mandatory Assertions |
|---|---|---|---|
| **Domain** | Entities, ValueObjects, Domain Services | ZERO MOCK (100% Real POCO) | State mutation, Invariant exceptions, Equality |
| **Application** | CQRS Commands & Queries (`IUseCase`) | NSubstitute for Repos/UoW/Services | Fail-Fast guard, Persistence calls, Result DTO |
| **Validation** | FluentValidation `AbstractValidator<T>` | ZERO MOCK (100% Real Validator) | `ShouldHaveValidationErrorFor`, `ShouldNotHaveAnyValidationErrors` |
| **Infrastructure** | Render Engines, Gotenberg, Storage | NSubstitute / FakeHttpMessageHandler | Zero LOH streams, HTTP contract, Error mapping |
| **Presentation** | Filters, Middlewares, Exception Handlers | Mock HttpContext / ActionContext | RFC 9457 ProblemDetails, Status code, Headers |
| **Integration** | HTTP Endpoints & DB Migrations | Real Testcontainers PostgreSQL & MinIO | HTTP Status, JSON wire contract, DB Row assertion |
| **Architecture** | Assemblies & Dependency Graph | Pure Reflection / NetArchTest | Boundary isolation, Layer direction, Sealed POCOs |

### 2.4 Test Project Folder Parity
```
SmkDoc.Tests/
  Domain/
    Entities/ # Aggregate & Entity Invariant Tests (Zero Mock 100%)
  Application/
    Modules/
      Authoring/ # UseCase SSoT Tests & Validator Tests
      Rendering/
      Integration/
      IdentityAccess/
  Infrastructure/ # Engine, Adapter & Stream Tests (Zero LOH)
  Api/ # Middleware, Filter & RFC 9457 ProblemDetails Tests
  Architecture/ # Clean Architecture Boundary Invariant Tests
  Common/
    Builders/ # Hybrid Builders (Mother + Builder + Implicit Cast)

SmkDoc.IntegrationTests/
  Fixtures/ # SmkDocApiFactory, PostgreSqlContainerFixture, MinioContainerFixture
  Persistence/ # Real EF Core migrations & query performance
  Repositories/ # Real database repository query tests
  Storage/ # Real MinIO S3 bucket upload/download tests
```

---

## 3. Level 3: Canonical Testing Archetypes (Surgical AST Recipes)

### 3.1 SSoT UseCase Test Archetypes (Archetype A vs Archetype B)
>> MANDATORY CANONICAL BLUEPRINT [RULE-TEST-001]:
* Follows DAMP (Descriptive And Meaningful Phrases) over DRY: explicitly declares Arrange, Act, and Assert in every test method.
* Class-scoped private mocks (`Substitute.For<T>()`) and a single `private TUseCase CreateSut()` factory method.
* Strictly 1 behavior per test method with 3-phase AAA naming (`Method_WhenCondition_ShouldExpectedResult`).
* Domain interactions asserted using `.Received(1)` and `.DidNotReceive()`.
* **The 3-Tier Guard Model & Zero Phantom Mocking Protocol**:
  - **Archetype A (`Create{Aggregate}UseCaseTests`)**: Mocks `ICurrentProjectContext` strictly because SUT consumes `ProjectId` via `projectContext.GetRequiredProjectId()`. Asserts fail-fast `TenantContextNotResolvedException`.
  - **Archetype B (`Update{Aggregate}UseCaseTests`, `List{Aggregate}sUseCaseTests`, `GetById`, `Delete`)**: Strictly PROHIBITS mocking `ICurrentProjectContext` or testing unresolved tenancy. SUT constructor omits context; ambient tenancy is guaranteed by Tier 1 Perimeter Guard and the 5-Layer Isolation Architecture. Verifies Two-Phase Explicit Concurrency via `ExpectedVersion`.

#### 3.1.1 Archetype A: Entity-Creating / Key-Consuming UseCase Test Blueprint
* Canonical Test Suite: `SmkDoc.Tests.Application.Modules.Authoring.Templates.Commands.CreateTemplateUseCaseTests`
* Invariant: Mocks `ICurrentProjectContext` strictly because SUT consumes `ProjectId` via `projectContext.GetRequiredProjectId()`. Asserts fail-fast `TenantContextNotResolvedException` (500) and zero persistence calls.

```csharp
public sealed class Create{Aggregate}UseCaseTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
    private readonly I{Aggregate}Repository _repository = Substitute.For<I{Aggregate}Repository>();
    private readonly ICurrentProjectContext _projectContext = Substitute.For<ICurrentProjectContext>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly FakeTimeProvider _timeProvider = new(FixedUtcNow);

    private Create{Aggregate}UseCase CreateSut() => new(_repository, _projectContext, _unitOfWork, _timeProvider);

    [Fact]
    public async Task ExecuteAsync_WhenContextUnresolved_ShouldThrowTenantContextNotResolvedException()
    {
        // ARRANGE: Context resolution throws fail-fast exception
        _projectContext.GetRequiredProjectId().Returns(_ => throw new TenantContextNotResolvedException());
        var sut = CreateSut();
        
        // ACT: Attempt to execute command
        var act = () => sut.ExecuteAsync(new Create{Aggregate}Command("Name", "slug"), CancellationToken.None);

        // ASSERT: Throws 500 equivalent and executes zero persistence writes
        await act.Should().ThrowAsync<TenantContextNotResolvedException>();
        _repository.DidNotReceive().Add(Arg.Any<{Aggregate}>());
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }
}
```

#### 3.1.2 Archetype B: ID-Based / EF-Filtered Query or Mutation UseCase Test Blueprint
* Canonical Test Suite: `SmkDoc.Tests.Application.Modules.Authoring.Templates.Commands.UpdateTemplateUseCaseTests`
* Invariant: Constructor strictly omits `ICurrentProjectContext` (zero phantom context mock). Verifies Two-Phase Explicit Concurrency via `ExpectedVersion`.

```csharp
public sealed class Update{Aggregate}UseCaseTests
{
    private readonly I{Aggregate}Repository _repository = Substitute.For<I{Aggregate}Repository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 6, 12, 0, 0, TimeSpan.Zero));

    private Update{Aggregate}UseCase CreateSut() => new(_repository, _unitOfWork, _timeProvider);

    [Fact]
    public async Task ExecuteAsync_WhenExpectedVersionMismatches_ShouldThrowPreconditionFailedException()
    {
        // ARRANGE: Repository returns entity with stale/mismatched version
        var entity = {Aggregate}Builder.Default.WithVersion(1).Build();
        _repository.FindByIdAsync(entity.Id, Arg.Any<CancellationToken>()).Returns(entity);

        var sut = CreateSut();
        
        // ACT: Provide command with conflicting ExpectedVersion
        var act = () => sut.ExecuteAsync(new Update{Aggregate}Command(entity.Id, "New Name", ExpectedVersion: 2), CancellationToken.None);

        // ASSERT: Fails fast with 412 PreconditionFailed before mutating state or committing
        await act.Should().ThrowAsync<PreconditionFailedException>();
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }
}
```

### 3.2 Domain Aggregate Invariant Test Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-TEST-002]:
* Canonical Test Suite: `SmkDoc.Tests.Domain.Entities.TemplateTests`
* 100% Real POCOs (prohibits `Substitute.For<{Aggregate}>()`).
* Verifies static `Create(...)` factory invariants, mutation verbs, and monotonic `Version` advance via `SetUpdated(now)`.

### 3.3 Isolated FluentValidation Test Blueprint (`TestValidate()`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-TEST-003]:
* Canonical Test Suite: `SmkDoc.Tests.Application.Modules.Authoring.Templates.Commands.CreateTemplateCommandValidatorTests`
* Tests FluentValidation rules in isolation via `TestValidate()`, asserting `ShouldHaveValidationErrorFor(x => x.Property)` or `ShouldNotHaveAnyValidationErrors()`.

### 3.4 Hybrid Object Mother / Test Builder Pattern
>> MANDATORY CANONICAL BLUEPRINT [RULE-TEST-004]:
* Canonical Builder: `SmkDoc.Tests.Common.Builders.TemplateBuilder`
* Pre-populated valid defaults (Object Mother) with fluent chain overrides (`With*`) and implicit cast operator:
  `public static implicit operator {Aggregate}({Aggregate}Builder builder) => builder.Build();`

### 3.5 Integration Test Blueprint (`SmkDocApiFactory` & Testcontainers)
>> MANDATORY CANONICAL BLUEPRINT [RULE-TEST-005]:
* Canonical Integration Harness: `SmkDoc.IntegrationTests.Fixtures.SmkDocApiFactory`
* Resides strictly under `SmkDoc.IntegrationTests` backed by Testcontainers (PostgreSQL, MinIO).
* Tests end-to-end HTTP pipeline, Tier 1 perimeter routing, RLS isolation, and database commits.

---

## 4. Level 4: Anti-Patterns & Unified Micro-Diffs

### [TRAP-TEST-001]: Shared God Fixture Mock Bleed
```diff
- public class {Verb}{Aggregate}UseCaseTests : IClassFixture<SharedGodFixture> { public {Verb}{Aggregate}UseCaseTests(SharedGodFixture f) => _f = f; }
+ public sealed class {Verb}{Aggregate}UseCaseTests { private readonly I{Aggregate}Repository _repo = Substitute.For<I{Aggregate}Repository>(); private {Verb}{Aggregate}UseCase CreateSut() => new(_repo); }
```
*Rationale: Shared fixtures carry forward mock state configurations and stub setups across tests, causing intermittent test order coupling.*

### [TRAP-TEST-002]: Over-Mocking Pure Domain Entities
```diff
- var aggregate = Substitute.For<{Aggregate}>(); aggregate.Name.Returns(name);
+ var aggregate = {Aggregate}.Create(projectId, name, slug, category, now); // 100% Real POCO
```
*Rationale: Mocking domain entities validates the mock engine instead of actual domain invariant enforcement and validation guards.*

### [TRAP-TEST-003]: Validation Logic Duplication in UseCase Slices
```diff
- [Fact] public async Task Execute_WhenSlugHasUppercase_Throws() { ... } // Duplicate field permutation in UseCase test
+ [Fact] public void Validate_WhenSlugHasUppercase_ShouldHaveError() => validator.TestValidate(command).ShouldHaveValidationErrorFor(c => c.Slug);
```
*Rationale: Duplicating field-level regex/boundary permutations inside UseCase tests slows test execution; test property rules in isolation via `TestValidate()` and keep exactly 1 fail-fast orchestration test in the UseCase suite.*

### [TRAP-TEST-004]: Ambient Clock Flakiness
```diff
- var result = await sut.ExecuteAsync(command, ct); result.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
+ var result = await sut.ExecuteAsync(command, ct); result.CreatedAt.Should().Be(fakeTimeProvider.GetUtcNow());
```
*Rationale: Asserting against non-deterministic system clocks causes flaky CI failures under CPU scheduling delays.*

### [TRAP-TEST-005]: Disk/Network I/O in Unit Test Project
```diff
- using var stream = File.OpenRead("test.pdf"); await dbContext.Database.MigrateAsync();
+ using var stream = new MemoryStream(pdfBytes); // SmkDoc.Tests must remain 100% in-memory; move I/O to SmkDoc.IntegrationTests
```
*Rationale: Performing disk writes or real database operations inside unit test suites degrades test velocity and causes dirty workspace states.*

### [TRAP-TEST-006]: Hidden Preconditions in Fixture Constructor
```diff
- public TestFixture() { _repo.GetByIdAsync(Arg.Any<Guid>()).Returns(new {Aggregate}(...)); }
+ [Fact] public async Task Test_Behavior() { _repo.GetByIdAsync(id).Returns(aggregate); var sut = CreateSut(); }
```
*Rationale: Hidden arrange setups in constructors make individual test cases opaque and violate strict 3-phase Arrange-Act-Assert clarity.*
