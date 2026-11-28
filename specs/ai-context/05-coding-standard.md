# 05 — C# 14 / .NET 10 Coding Standards, Automated Governance, EF Core 10 & Security Rules

<context_scope>
DocumentId: 05-coding-standard
Role: Authoritative SSoT for compile-time automated governance, C# 14 / .NET 10 language idioms, code-level SOLID/KISS/DRY/YAGNI principles, async/concurrency semantics, two-tier validation boundaries, System.Text.Json & JSON Schema payload rules, EF Core 10 data access, document-engine memory/security guardrails, and complexity ceilings.
PriorityOrder:
  1_UniversalStandard: Automated compiler/analyzer governance (Section 1), C# 14 language idioms (Section 2), code-level SOLID/KISS/DRY/YAGNI (Section 3), async/concurrency semantics (Section 4), and complexity ceilings (Section 9).
  2_SystemAndToolingStandard: Two-tier validation boundary (Section 5), System.Text.Json & JSON Schema standards (Section 6), EF Core 10 persistence rules (Section 7), and zero-LOH memory pooling (Section 8).
  3_DomainWorkflowApplication: OpenXML (Zip-Bomb/XXE) & Scriban sandbox safety (Section 8), and AI coding guardrails (Section 10).
DoNotDuplicateHere:
  - Macro Clean Architecture layer topology & port placement -> see `01-architecture.md`
  - Structural design patterns & DI container lifecycle matrix -> see `02-design-patterns.md`
  - System NFR budgets, HybridCache & Spool-Before-Commit sequence -> see `03-system-design.md`
  - Exception-driven error policy (No Result<T> monad), `[LoggerMessage]` & Polly v8 -> see `04-error-handling.md`
  - Naming conventions, folder layout, Git commits & REST API `ApiResponse<T>` wire envelopes -> see `06-conventions.md`
  - Test pyramid, NetArchTest & CI test execution pipeline -> see `09-testing-quality.md`
</context_scope>

---

## 1. Automated Compile-Time Governance & Static Analysis Gates

<automated_compiler_governance>
# Standards are enforced automatically by the compiler and Roslyn analyzers so violations fail `dotnet build` immediately.

| Governance Layer | Configuration / Analyzer Package | Build-Breaking Enforcement Scope |
|---|---|---|
| **Compiler Strictness (`Directory.Build.props`)** | `net10.0`, `<LangVersion>14.0</LangVersion>`, `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<ImplicitUsings>enable</ImplicitUsings>` | Zero nullable warnings (`CS86xx`), zero unused variables, mandatory file-scoped namespaces across all projects. |
| **.NET SDK Code Quality & Style** | `<AnalysisLevel>latest-all</AnalysisLevel>`, `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>` | Enforces `.editorconfig` rules, `CA1852` (seal internal/leaf types), `CA2000` (dispose scoped objects), `CA1307`/`CA1309` (ordinal string comparison), and `SYSLIB1045` (`[GeneratedRegex]`). |
| **Banned API Gate (`BannedSymbols.txt`)** | `Microsoft.CodeAnalysis.BannedApiAnalyzers` | Hard compile-time error if code references: `DateTime.Now`, `DateTime.UtcNow`, `Thread.Sleep`, `Task.Result`, `Task.Wait`, `Task.GetAwaiter().GetResult()`, `Database.EnsureCreated`, `FromSqlRaw`, `Newtonsoft.Json`, or `System.Drawing` (`libgdiplus`). |
| **Async & Threading Gate** | `Microsoft.VisualStudio.Threading.Analyzers` (`VSTHRD`) | Hard compile-time error on `async void` (`VSTHRD100`), synchronous blocking on async work (`VSTHRD002`, `VSTHRD103`), and unawaited tasks (`VSTHRD110`). |
| **Complexity & Code Smell Gate** | `SonarAnalyzer.CSharp` | Fails build when Cognitive Complexity exceeds `15` (`S3776`), parameter count exceeds ceilings (`S107`), or catch blocks are empty (`S2486`). |

### 1.2 Approved Open-Source & Zero-Native-GDI (`libgdiplus`-Free) Library Matrix
To prevent Linux container crashes (`PlatformNotSupportedException` from `System.Drawing.Common` / `libgdiplus`) and commercial/AGPL license contamination, only these vetted permissive-license (MIT / Apache-2.0 / BSD) packages are permitted for document processing:

| Capability | Approved NuGet Package (License) | Strictly Banned Alternatives (`❌ Reason`) |
|---|---|---|
| **QR Code Generation (`qrcode`)** | **`QRCoder`** (`SvgQRCode` / `PngByteQRCode`, MIT) or **`Net.Codecrete.QrCodeGenerator`** (MIT) — 100% managed C#, zero `System.Drawing` | ❌ `QRCoder.Bitmap` (`System.Drawing.Common` / `libgdiplus`), `IronBarCode` (Commercial) |
| **1D/2D Barcodes (`barcode`)** | **`ZXing.Net`** (Apache-2.0, using pure SVG or raw byte pixel renderer) | ❌ Any barcode library requiring `System.Drawing.Bitmap` or GDI+ native DLLs |
| **Word `.docx` Processing** | **`DocumentFormat.OpenXml`** (MIT) | ❌ `Spire.Doc`, `Aspose.Words`, `GemBox` (Commercial licenses) |
| **Excel `.xlsx` Processing** | **`ClosedXML`** (MIT) | ❌ `EPPlus` v5+ (Polyform Noncommercial license trap) |
| **HTML Templating & JSON Schema** | **`Scriban`** (BSD-2-Clause) & **`JsonSchema.Net`** (MIT, Draft 2020-12) | ❌ `RazorEngine` (Unmaintained/memory leaks), `Newtonsoft.Json.Schema` (Commercial quota limit) |
| **PDF Inspection & Unit Testing** | **`PdfPig`** (`UglyToad.PdfPig`, Apache-2.0) & built-in **`xUnit Assert.*`** (Apache-2.0) | ❌ `iText7` / `iTextSharp` (AGPL viral license), `FluentAssertions` v8+ (Xceed commercial license trap) |
</automated_compiler_governance>

---

## 2. Modern C# 14 / .NET 10 Language & Type-System Standards

<csharp14_language_standards>

### 2.1 Core C# 14 / .NET 10 Language Idioms

| Feature / Construct | Mandatory Standard | Micro-Idiom (`❌ Bad` -> `✅ Good`) |
|---|---|---|
| **Class Sealing (`CA1852`)** | Mark every concrete Handler, Validator, Adapter, Controller, and Exception `sealed` unless designed as an abstract base class. | ❌ `public class RenderHandler` -> ✅ `public sealed class RenderHandler` |
| **Immutability (`record` & `required`)** | Declare Commands, Queries, DTOs, Domain Events, and Value Objects as `public sealed record` (or `readonly record struct` for Strongly-Typed IDs) using `init` / `required`. | ✅ `public sealed record TemplateDto(Guid Id, string Name);` |
| **Primary Constructors** | Use primary constructors on all DI-injected classes (`Handler`, `Adapter`, `Controller`, `Middleware`). Never reassign primary constructor parameters. | ✅ `public sealed class GetTemplateByIdQueryHandler(ITemplateReadModel readModel)` |
| **C# 14 `field` Keyword** | Use the C# 14 contextual `field` keyword inside property accessors for inline guard/normalization instead of declaring manual `private` backing fields. | ❌ `private string _name; public string Name { get => _name; init => _name = value.Trim(); }` -> ✅ `public string Name { get; init => field = Guard.NotNullOrWhiteSpace(value); }` |
| **C# 14 `extension(T)` Blocks** | Group extension methods and extension properties inside C# 14 `extension(T source)` blocks rather than legacy `this T source` static method clutter. | ✅ `extension(TemplateVersionStatus status) { public bool IsEditable => status is TemplateVersionStatus.Draft; }` |
| **C# 14 Null-Conditional Assignment & Unbound `nameof`** | Use `?.=` for conditional mutations and `nameof(Generic<,>)` without dummy type arguments. | ❌ `nameof(IRequestHandler<object, object>)` -> ✅ `nameof(IRequestHandler<,>)` |
| **Exhaustive Pattern Matching** | Use `switch` expressions with property patterns (`is { Status: Published }`), `is null` / `is not null`, and `_ => throw new UnreachableException()` for enum exhaustiveness. | ❌ `if (v != null && v.Status == Draft)` -> ✅ `if (v is { Status: TemplateVersionStatus.Draft })` |
| **Collection Expressions & `params ReadOnlySpan<T>`** | Use collection expressions (`[...]`), expose `IReadOnlyList<T>` / `IReadOnlyCollection<T>` on contracts, and use `params ReadOnlySpan<T>` on variadic helpers to avoid heap array allocations. | ❌ `new List<string>()` -> ✅ `IReadOnlyList<string> Tags { get; } = [];` |
| **`FrozenDictionary` & LINQ `.CountBy()` / `.AggregateBy()`** | Use `FrozenDictionary` / `FrozenSet` for static lookup tables (MIME types, engine strategies per Pattern I2) and `.CountBy()` / `.AggregateBy()` instead of `.GroupBy().Select()`. | ✅ `items.CountBy(x => x.Status)` |
| **`System.Threading.Lock`** | Use `.NET 9/10` `System.Threading.Lock` instead of `lock (new object())` whenever in-memory synchronization is required. | ❌ `private readonly object _sync = new();` -> ✅ `private readonly Lock _sync = new();` |
| **Time (`TimeProvider`) & UUIDv7** | Inject `TimeProvider` (`timeProvider.GetUtcNow()`) for all timestamps. Use `Guid.CreateVersion7()` inside Strongly-Typed ID `.New()` factories (Pattern D2). | ❌ `DateTime.UtcNow` / `Guid.NewGuid()` -> ✅ `timeProvider.GetUtcNow()` / `Guid.CreateVersion7()` |
| **Numeric Precision** | Use `decimal` for currency, tax, and financial calculations; use `long` for byte sizes (`FileSizeBytes`) and optimistic concurrency `Version`. Never use `float` or `double` for money. | ❌ `double TotalAmount` -> ✅ `decimal TotalAmount` |
| **Value Object vs. Primitive (`DEC-15`)** | Create Value Objects **only** for formatted/normalized/composite domain scalars (`TemplateSlug`, `EmailAddress`, `DatasetAlias`, `Sha256Hash`, `TenantQuota`). Use plain `string` + `Guard.NotNullOrWhiteSpace` for display text (`Name`, `Description`, `Category`). | ❌ `new TemplateName(name)` -> ✅ `Guard.NotNullOrWhiteSpace(name, nameof(name))` |

### 2.2 String, Regex & Local Resource Disposal Discipline
- **Culture-Invariant String Operations & Unicode `NFC` (`CA1307`/`CA1309`):** Every `string.Equals`, `StartsWith`, `EndsWith`, `Contains`, `IndexOf`, and dictionary key comparer MUST explicitly pass `StringComparison.Ordinal` or `StringComparison.OrdinalIgnoreCase` (`StringComparer.Ordinal`). All incoming template/variable strings bound for document rendering MUST be normalized with `.Normalize(NormalizationForm.FormC)` (`NFC`) to prevent decomposed Thai vowel/tone-mark rendering defects (`08-domain-glossary.md` Section 5.3).
- **Source-Generated `[GeneratedRegex]` & `SearchValues<char>` (`SYSLIB1045`):** Runtime `new Regex(...)` is prohibited. Use `SearchValues<char>` for character-set validation, or compile-time `[GeneratedRegex("...", RegexOptions.Compiled | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]` with an explicit ReDoS timeout (`100ms`–`1000ms`).
- **Deterministic Local Disposal (`using var` / `await using var` — `CA2000`):** Every method-local `IDisposable` / `IAsyncDisposable` (`HybridSpoolStream`, `JsonDocument`, `ZipArchive`, `NpgsqlConnection`, `IMemoryOwner<byte>`) MUST be bound with `using var` or `await using var` (preferring `await using` when `IAsyncDisposable` is supported), except when stream ownership is handed off to `FileStreamResult` (per `02-design-patterns.md` Section 3.2).
</csharp14_language_standards>

---

## 3. Code-Level SOLID, KISS, DRY, YAGNI & Clean Readability Rules

<solid_kiss_dry_yagni_rules>
# Actionable code-level design and readability principles (complementing macro layer topology in 01-architecture.md).

### 3.1 Code-Level SOLID, KISS, DRY & YAGNI Matrix
| Principle | Concrete C# Coding Rule | Prohibited Violation (`❌`) |
|---|---|---|
| **SRP & Pure Domain Logic (Testability)** | Domain Entities, Aggregates, Value Objects, and Domain Services must be **100% pure in-memory logic** with zero I/O dependencies (`AppDbContext`, `HttpClient`, `MinioStorageAdapter`, `ILogger`). Pass external data or `TimeProvider` timestamps into domain methods so 100% of business rules can be unit-tested in `< 1ms` without mocks or containers. | Injecting repositories or infrastructure clients into a Domain Entity or calling static I/O inside domain methods. |
| **OCP (Open/Closed via Strategy)** | Extend platform capabilities (new document formats, new database providers, new queue brokers) by implementing the relevant Port interface (`IRenderEngine`, `ISqlDriverStrategy`, `IDocumentJobQueue`) and registering via DI (Pattern I2). | Modifying existing Command Handlers with growing `if (format == "PDF") ... else if (format == "DOCX")` branches. |
| **LSP & ISP (Role-Segregated Ports)** | Keep port interfaces narrow (`<= 4` methods) and split by role (`ITemplateReadModel` for reads vs. `ITemplateRepository` for writes). Every adapter must honor the full interface contract. | Creating fat `IGenericService` interfaces or throwing `NotImplementedException` in an adapter implementation. |
| **DIP (Depend on Abstractions at Boundaries)** | Application Handlers depend exclusively on Domain types and Application/Domain Port interfaces (`IStoragePort`, `IDocumentSynthesizer`, `ITenantContext`)—never on concrete `SmkDoc.Infrastructure` classes (`MinioStorageAdapter`, `GotenbergPdfRenderer`, `AppDbContext`). | Referencing any `SmkDoc.Infrastructure.*` namespace inside `SmkDoc.Application` or `SmkDoc.Domain`. |
| **KISS & YAGNI (Zero Speculative Abstraction)** | Write the simplest direct C# code that satisfies the current requirement. Do **NOT** create `1:1` interfaces for internal in-layer helper classes that are not architectural ports or mocked boundaries. | Creating `ITemplateVariableParser` for a pure deterministic in-memory parser class, or building generic `<TEntity, TDto>` reflection frameworks. |
| **DRY vs. False Coupling (Rule of Three)** | Centralize shared **business invariants** into a Value Object or Domain Method once used in multiple places. **NEVER apply false DRY across vertical-slice API contracts**: keep `Create*Command`, `Update*Command`, and their FluentValidation validators separate even if fields overlap. | Inheriting `UpdateTemplateCommand : CreateTemplateCommand` or sharing a base validator across distinct API endpoints. |

### 3.2 Clean Code Readability & The `"new" is Glue` Object Creation Rule
- **`"new" is Glue` (Separate Collaborator Wiring from Data Construction):**
  - **NEVER `new` Collaborators or Services in Methods:** Instantiating services, engines, validators, repositories, or I/O clients (`new DocxParser()`, `new HttpClient()`, `new CreateTemplateCommandValidator()`) inside a method is prohibited. Inject all behavior collaborators via Primary Constructor (or an injected Factory).
  - **NEVER `new` Entities or Value Objects Directly:** Construct Domain Entities, Aggregates, Value Objects, and Strongly-Typed IDs exclusively through expressive **Static Factory Methods** (`Template.Create(...)`, `TemplateSlug.Create(...)`, `TemplateId.New()`).
  - **Where `new` IS Permitted in Methods:** Pure immutable **Data Records** (`Command`, `Query`, `*Dto`, `ApiResponse<T>`), **Typed Exceptions** (`throw new BusinessRuleViolationException(...)`), and **Method-Local Pooled/Spool Streams** bound with `using var` (`await using var spool = new HybridSpoolStream();`).
- **Single Level of Abstraction (SLAP) & Unindented Happy Path:**
  - Place all precondition/null/state guard clauses (`if (...) throw ...;`) at the top of the method so the main "Happy Path" remains completely unindented (`Nesting Depth <= 2`).
  - Extract complex compound boolean checks (`> 2` conditions) into a self-documenting local boolean variable (`var isEligibleForRetry = ...;`) or a C# 14 extension property.
  - Eliminate magic numbers and raw string literals in logic; use typed enums or named constants (`AuthorizationPolicies.*`, `StorageBuckets.*`, `ErrorCodes.*`).

### 3.3 5-Way Logic Decomposition Taxonomy (Pipeline vs. Workflow vs. Engine vs. Domain vs. Extension)
To keep code highly readable and eliminate vague `*Helper` / `*Utils` dumping grounds, every piece of logic has one deterministic home:

| Logic Category | Canonical Construct & Location | Readability Role | Prohibited Anti-Pattern (`❌`) |
|---|---|---|---|
| **1. Cross-Cutting Pipeline** | `IPipelineBehavior<TRequest, TResponse>` (`Application/Common/Behaviors/`) | Wraps **every** request uniformly (Logging, Tenant Guard, Validation, Idempotency) so Handlers contain zero cross-cutting boilerplate. | Calling `validator.ValidateAsync()` or logging start/stop manually inside a Handler. |
| **2. Top-Level Use-Case Workflow** | MediatR `CommandHandler` / `QueryHandler` (`Application/Features/{Module}/{Slice}/`) | Reads like a **4-step newspaper summary** (`<= 35 LOC`): `1. Parse VOs -> 2. Check Preconditions -> 3. Call Domain/Engine -> 4. Commit & Map`. | Embedding multi-step byte loops, XML parsing, or SQL building directly inside `Handle()`. |
| **3. Multi-Step Subsystem Workflow** | Stateless **Application Engine** (`Application/Features/{Module}/Abstractions/`, e.g., `IDocumentSynthesizer`) | Coordinates multi-port processing (DataBind $\rightarrow$ Render $\rightarrow$ Spool SHA-256 $\rightarrow$ MinIO Upload) shared by API and Worker. | Stuffing 8 dependencies into a single God Handler or creating a 1:1 pass-through `*Service`. |
| **4. Business Rule & State Transition** | **Rich Domain Aggregate Method** or **Value Object** (`Domain/{Module}/`) | Encapsulates state mutation, concurrency version checks, and formatting (`template.PublishVersion(...)`, `TemplateSlug.Create(...)`) per **Tell, Don't Ask**. | Static `TemplateHelper.Publish(template)` methods or mutating entity properties from a Handler. |
| **5. Pure Shape Transformation** | **C# 14 `extension(T)` Block** (`{Aggregate}Mappings.cs` or `{Enum}Extensions.cs` inside the owning module) | Pure, deterministic, 100% I/O-free projections (`template.ToDto()`, `status.IsTerminal`). | Global `Common/Helpers/StringUtils.cs` grab-bag classes or extension methods that perform I/O. |
</solid_kiss_dry_yagni_rules>

---

## 4. Async / Await & Concurrency Standards

<async_and_concurrency_standards>
AsyncRules:
  1_CancellationTokenPropagation:
    Rule: "Every async method across Controllers, MediatR Handlers, Repositories, ReadModels, and Infrastructure Adapters MUST accept `CancellationToken ct = default` as its final parameter and forward `ct` to every downstream async call."
  2_ZeroSyncOverAsync:
    Rule: "`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`, and `Thread.Sleep()` are banned at compile time (`BannedSymbols.txt` + `VSTHRD002`)."
  3_BanAsyncVoid:
    Rule: "`async void` is forbidden everywhere (`VSTHRD100`). All async methods must return `Task`, `Task<T>`, `ValueTask`, or `ValueTask<T>`."
  4_ValueTaskDiscipline:
    Rule: "Use `Task<T>` by default for Application Ports and Handlers. Use `ValueTask<T>` strictly on high-frequency hot paths that frequently complete synchronously (e.g., L1 memory cache hits, `IExceptionHandler.TryHandleAsync`, or `SaveChangesInterceptor.SavingChangesAsync`), and NEVER `await` a `ValueTask` more than once (`CA2012`)."
  5_NoConfigureAwaitNoise:
    Rule: "Do NOT append `.ConfigureAwait(false)` in Domain, Application, Infrastructure, or Host assemblies (ASP.NET Core and .NET Background Workers have no `SynchronizationContext`)."
  6_BoundedParallelism:
    Rule: "Never wrap I/O calls in `Task.Run(...)` and never execute unbounded `Task.WhenAll(items.Select(...))` against external services or the same scoped `AppDbContext`. Use `Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, ...)` with isolated scopes when bounded concurrency is needed."
</async_and_concurrency_standards>

---

## 5. Two-Tier Validation Boundary (`FluentValidation` vs. Domain Invariants)

<validation_boundary_standards>
# Clear separation preventing duplicated validation logic between Application and Domain layers.
# Note: Per 04-error-handling.md and ADR-0007, all validation and domain violations throw typed exceptions (never Result<T> monads).

| Validation Tier | Owning Layer & Mechanism | What It Validates | Exception Thrown (`HTTP Status`) |
|---|---|---|---|
| **Tier 1: Input Shape & Request Guard** | **Application Layer** (`AbstractValidator<TRequest>` executed automatically by `ValidationBehavior`) | Non-empty request fields, string length ceilings, regex format checks, collection size limits (`<= 500` items per batch `DocumentJob` per `03-system-design.md` Section 1), valid enum values. **Zero DB/IO calls allowed inside validators.** | `ValidationException` -> `422 Unprocessable Entity` (with RFC 6901 JSON Pointer `errors[]`) |
| **Tier 2: Domain Invariants & State Transitions** | **Domain Layer** (Value Object `Create()`, Aggregate Root factory/mutation methods) | Value Object canonical normalization, state machine transition legality (`Draft -> Published`), cross-entity aggregate consistency, optimistic version pre-check (`EnsureVersionMatches(expectedVersion)`). | `DomainValidationException` (`422`) / `BusinessRuleViolationException` (`409`) / `ConcurrencyVersionMismatchException` (`412`) |
</validation_boundary_standards>

---

## 6. JSON Serialization (`System.Text.Json`) & JSON Schema Payload Standards

<json_serialization_and_schema_standards>
# Dedicated standard governing JSON wire serialization, dynamic template variable parsing, and JSON Schema Draft 2020-12 contracts.

| Standard Area | Mandatory Rule |
|---|---|
| **Serializer Engine & Options** | Use `System.Text.Json` exclusively (`Newtonsoft.Json` is banned at compile time). Configure central `JsonSerializerOptions` (and `[JsonSerializable]` contexts where applicable) with `PropertyNamingPolicy = JsonNamingPolicy.CamelCase`, `RespectNullableAnnotations = true`, `MaxDepth = 32`, `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`, and `JsonStringEnumConverter` (enums always serialize as explicit strings, never magic integers). |
| **Canonical Data Representations** | **Timestamps:** ISO-8601 UTC (`DateTimeOffset` -> `"2026-11-28T02:00:00Z"`). **Identifiers:** lowercase hyphenated UUID (`Guid`). **Numbers/Currency:** standard JSON numbers mapped to `decimal` (`JsonNumberHandling.Strict`, rejecting `NaN` / `Infinity`). **Binary Hashes:** lowercase 64-character hex string (`Sha256Hex`). |
| **JSON Schema Draft 2020-12 Contract** | `TemplateVersion.VariableSchema` MUST conform to **JSON Schema Draft 2020-12** (`https://json-schema.org/draft/2020-12/schema`). Before dispatching any render job to `Scriban`, `OpenXML`, or `Gotenberg`, validate the incoming `variables` JSON payload against `VariableSchema`. On failure, throw `DomainValidationException` (`SCHEMA_VALIDATION_FAILED`, `422`) with exact RFC 6901 JSON Pointers (`/variables/customer/taxId`). |
| **Zero-Boxing Dynamic Payload DOM** | Parse dynamic `variables` payloads using read-only `JsonDocument` / `JsonElement` (disposed via `using var`) or `Utf8JsonReader`. **NEVER deserialize arbitrary user JSON into `Dictionary<string, object>` or `dynamic`** (prevents heap boxing and type-confusion vulnerabilities). |
| **Payload Size & Depth Quotas** | Enforce strict request limits matching `03-system-design.md` Section 1: Maximum JSON request body `<= 5 MB`; Batch `DocumentJob` items `<= 500` items per job; maximum JSON object nesting depth `<= 16`. |
</json_serialization_and_schema_standards>

---

## 7. EF Core 10 & Data Access Standards

<ef_core_data_access_standards>
PersistenceRules:
  1_ReadSideQueryOptimization:
    Rule: "All read-side queries (`I{Module}ReadModel` in `SmkDoc.Infrastructure/Persistence/ReadModels/`) MUST chain `.AsNoTracking()` and project directly to the target `*Dto` using `.Select(x => new ...)` before materializing (`.FirstOrDefaultAsync(ct)` / `.ToListAsync(ct)`). Never load full Aggregate Roots just to map a read DTO."
  2_WriteSideChangeTracking:
    Rule: "Load Aggregate Roots via `I{Aggregate}Repository.FindByIdAsync(id, ct)` (tracked), invoke domain mutation methods (`template.PublishVersion(...)`), and call `await unitOfWork.CommitAsync(ct)`. NEVER call `dbContext.Update(entity)` on an already-tracked aggregate (it marks every column modified and overwrites concurrent updates)."
  3_SplitQueryAndZeroLazyLoading:
    Rule: "Lazy loading proxies (`UseLazyLoadingProxies`) are banned. When an Aggregate Root repository loads more than one child collection (`Include`), chain `.AsSplitQuery()` to prevent SQL Cartesian explosion."
  4_MandatoryPaginationAndRowCaps:
    Rule: "Every collection query endpoint MUST enforce server-side pagination (`Page >= 1`, `PageSize` clamped to `1..100`, default `20`) with a deterministic `.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)` before `.Skip().Take()`. Unbounded `.ToListAsync(ct)` on tenant tables is prohibited."
  5_NativeJsonbMapping:
    Rule: "Map structured JSONB columns (such as `TemplateVersion` variable schemas and `GenerationLog` metadata) using EF Core 10 `.ToJson()` owned-entity builders (or native `JsonDocument` mapping) rather than unindexed serialized `text` columns."
  6_MigrationSafety:
    Rule: "`Database.EnsureCreated()` and `Database.MigrateAsync()` at API startup are prohibited in production; schema migrations run as an isolated deployment step and must be backward-compatible with rolling deployments."
</ef_core_data_access_standards>

---

## 8. Memory Pooling, Stream Safety & Document-Engine Security

<memory_and_security_standards>
MemoryAndStreamDiscipline:
  1_ZeroLargeObjectHeapAllocations:
    Rule: "Payloads `>= 85,000 bytes` allocate directly on the .NET Large Object Heap (LOH), causing GC pauses under M2M batch load. NEVER call `MemoryStream.ToArray()`, `File.ReadAllBytesAsync()`, or `new byte[length]` for document templates or rendered outputs."
  2_SpoolingAndPooledBuffers:
    Rule: "Stream all rendered outputs through `HybridSpoolStream` (renting a `64 KB` buffer from `ArrayPool<byte>.Shared` in RAM and spilling payloads `> 64 KB` to a temporary `FileOptions.DeleteOnClose` disk file per `03-system-design.md` Section 4) and pipe data asynchronously via `await source.CopyToAsync(destination, 65_536, ct)`."

DocumentEngineSecurityControls:
  1_OpenXmlZipBombAndXxeDefense:
    Rule: "Before parsing any uploaded `.docx` or `.xlsx` archive, enforce the `03-system-design.md` Section 1 limits: max compressed upload size `<= 20 MB`, max uncompressed total size `<= 50 MB`, max compression ratio `<= 100:1`, max zip entries `<= 1,000`, and `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }`."
  2_ScribanTemplateSandboxLimits:
    Rule: "Every `Scriban.TemplateContext` evaluation MUST set `LoopLimit = 10_000`, `RecursiveLimit = 64`, `StrictVariables = true`, and expose only pure data DTOs via `ScriptObject` (never expose CLR `System.*` types, `Type`, or file/network delegates)."
  3_SqlParameterizationAndReadOnlyExternalQueries:
    Rule: "Never concatenate user or template strings into SQL (`FromSqlRaw($\"...\")` is banned; use `FromSqlInterpolated` or Dapper `CommandDefinition` with `@parameters`). External tenant dataset queries must enforce provider-specific read-only guards (`SET TRANSACTION READ ONLY` on PostgreSQL/MySQL; `ApplicationIntent=ReadOnly` + `SELECT`/`WITH`-only SQL keyword guard + mandatory `transaction.RollbackAsync` in `finally` on SQL Server per `10-integrations.md §2.4`) with `CommandTimeout = 15s` and a `10,000` row ceiling."
  4_ExplicitEndpointAuthorization:
    Rule: "Every Controller class MUST declare `[Authorize(Policy = ...)]` (using the canonical `AuthorizationPolicies` constants from `03-system-design.md` Section 3.1). Anonymous access requires an explicit `[AllowAnonymous]` attribute restricted strictly to `/health/*` and `/api/v1/auth/login`."
</memory_and_security_standards>

---

## 9. Code Size, Complexity Ceilings & Commenting Discipline

<complexity_and_commenting_standards>
# Pragmatic complexity gates preventing "God Handlers" while avoiding unnecessary micro-class fragmentation.

| Metric / Construct | Target Ceiling | Refactoring Trigger Action |
|---|---|---|
| **MediatR `Handle()` Method Body** | `<= 35 LOC` (Executable lines) | Keep linear orchestration (`Load -> Domain Method -> Persist -> Return DTO`). Extract complex multi-engine rendering or parsing loops into a cohesive Application Engine (`Features/{Module}/Abstractions/`). |
| **General Method Body** | `<= 40 LOC` | Extract cohesive private helper methods or dedicated strategy classes. |
| **Cyclomatic / Cognitive Complexity** | `<= 15` per method (`S3776`) | Simplify nested `if/else` chains using guard clauses (early `return`/`throw`) and C# 14 `switch` expressions. |
| **Maximum Nesting Depth** | `<= 2` levels | Invert conditions into top-of-method guard clauses. |
| **Method Parameter Count** | `<= 4` parameters (`S107`) | Group related parameters into a `sealed record` parameter object. |
| **Constructor DI Dependencies** | `<= 5` injected services | A class injecting `> 5` dependencies violates Single Responsibility (SRP) and fails `NetArchTest` (`01-architecture.md` Section 5); extract a cohesive Engine or Domain method. |
| **Class / File Length** | `<= 300 LOC` per file | Enforce `1 Public Type = 1 Physical File` (except closely bound request/response records in the same vertical slice file if total `< 150 LOC`). |

CommentingDiscipline:
  1_ExplainWhyNotWhat: "Write comments ONLY to explain non-obvious architectural rationale (`// <Why: spool to temp file before opening DB transaction to prevent connection pool starvation>`), security constraints, or external protocol quirks. Never write comments that merely restate the C# syntax."
  2_ZeroCommentedOutCode: "Never commit commented-out code blocks or open-ended `// TODO` markers without an actionable issue reference."
  3_PublicContractXmlDocs: "Add concise `/// <summary>` XML documentation on public API Controller actions (for OpenAPI generation) and shared Application/Domain port interfaces; omit boilerplate XML docs on internal/sealed implementation classes."
</complexity_and_commenting_standards>

---

## 10. AI Coding Standard Guardrails

<ai_coding_guardrails>
# Explicit guardrails reinforcing Sections 1–9 against common LLM C# coding defects.

Trap1_OmittingCancellationTokenOrUsingSyncOverAsync:
  Symptom: "Calling `.ToListAsync()`, `.CommitAsync()`, or `httpClient.SendAsync()` without passing `ct`, or calling `.Result` / `.GetAwaiter().GetResult()`."
  WhyBad: "Prevents request cancellation when an M2M client disconnects and fails compile-time `BannedSymbols.txt` / `VSTHRD002` checks (violates Sections 1 & 4)."
  Guardrail: "Thread `CancellationToken ct` through every async signature and pass it into every async library call."

Trap2_CallingDbContextUpdateOnTrackedAggregates:
  Symptom: "Calling `dbContext.Templates.Update(template)` after loading `template` from `ITemplateRepository.FindByIdAsync` and mutating a property."
  WhyBad: "Forces EF Core to mark every column in the row as modified, generating bloated SQL `UPDATE` statements and bypassing granular change tracking (violates Section 7 `2_WriteSideChangeTracking`)."
  Guardrail: "Mutate the tracked Aggregate Root via its domain methods and call `await unitOfWork.CommitAsync(ct)` directly."

Trap3_BufferingDocumentBytesIntoMemoryStreamToArray:
  Symptom: "Calling `memoryStream.ToArray()` or `await File.ReadAllBytesAsync(path, ct)` when handling templates or rendered PDF/DOCX/XLSX outputs."
  WhyBad: "Allocates multi-megabyte `byte[]` arrays on the Large Object Heap (LOH), triggering full Gen-2/LOH garbage collection pauses under concurrent load (violates Section 8 `1_ZeroLargeObjectHeapAllocations`)."
  Guardrail: "Stream all document payloads through `HybridSpoolStream` using `Stream.CopyToAsync(..., 65_536, ct)` backed by `ArrayPool<byte>.Shared`."

Trap4_PerformingDatabaseIoInsideFluentValidation:
  Symptom: "Injecting `ITemplateRepository` or `AppDbContext` into an `AbstractValidator<T>` (`RuleFor(...).MustAsync(...)`) to check slug uniqueness."
  WhyBad: "Couples pure input syntax validators to database I/O, slows down validation pipeline execution, and remains vulnerable to race conditions (violates Section 5 `Tier 1`)."
  Guardrail: "Keep `FluentValidation` strictly I/O-free for request shape/format checks; perform uniqueness checks in the Command Handler backed by a PostgreSQL unique constraint."

Trap5_UsingDateTimeNowOrGuidNewGuidOnEntities:
  Symptom: "Calling `DateTime.UtcNow`, `DateTime.Now`, or random `Guid.NewGuid()` when creating domain entities or `OutboxMessage` records."
  WhyBad: "Random v4 UUIDs cause severe B-Tree page splits in PostgreSQL indexes, and static `DateTime.UtcNow` breaks compile-time `BannedSymbols.txt` and deterministic testing (violates Sections 1 & 2)."
  Guardrail: "Inject `TimeProvider` (`timeProvider.GetUtcNow()`) and generate sequential primary keys with `Guid.CreateVersion7()` via Strongly-Typed ID `.New()`."

Trap6_UnboundedOpenXmlOrScribanOrJsonDictionaryDeserialization:
  Symptom: "Opening an uploaded `.docx`/`.xlsx` stream without checking uncompressed entry sizes (`<= 50 MB`), running `scribanTemplate.RenderAsync()` without loop limits, or deserializing dynamic `variables` into `Dictionary<string, object>`."
  WhyBad: "Exposes the worker/API pod to Zip-Bomb OOM crashes, XXE injection, infinite template loop DoS, or massive boxing allocations (violates Sections 6 & 8)."
  Guardrail: "Enforce the Section 8 archive size/ratio guardrails (`<= 20 MB` compressed / `<= 50 MB` uncompressed), Scriban `LoopLimit` / `RecursiveLimit` quotas, and parse dynamic JSON with `using var doc = JsonDocument.Parse(...)` validated against JSON Schema Draft 2020-12."

Trap7_NullForgivingOperatorOrSpeculativeInterfaceAbuse:
  Symptom: "Appending `!` (`template.CurrentVersion!.Content`) to silence `CS8602`, or creating a `1:1` header interface (`IXxxHelper`) for an internal in-layer helper class."
  WhyBad: "Defeats `<Nullable>enable</Nullable>` safety (turning compile warnings into runtime `NullReferenceException` crashes) and bloats the codebase with speculative YAGNI abstractions (violates Sections 2 & 3)."
  Guardrail: "Use pattern matching (`if (template.CurrentVersion is not { } version) throw new NotFoundException(...);`) to narrow nullable references, and only create interfaces for true cross-layer ports or polymorphic strategies."

Trap8_CultureSensitiveStringOrRuntimeRegexOrUndisposedLocalResource:
  Symptom: "Calling `str.StartsWith(\"smk_\")` without `StringComparison.Ordinal`, instantiating `new Regex(pattern)` at runtime, or omitting `using var` / `await using var` on local `HybridSpoolStream` / `JsonDocument` / `ZipArchive` instances."
  WhyBad: "Causes culture-dependent bugs (`CA1307`), ReDoS CPU hangs (`SYSLIB1045`), and file-handle or pooled-memory leaks (`CA2000`) (violates Section 2.2)."
  Guardrail: "Pass `StringComparison.Ordinal` on all string comparisons, use `[GeneratedRegex(..., matchTimeoutMilliseconds: 100)]` or `SearchValues<char>`, and bind every local disposable with `using var` or `await using var`."
</ai_coding_guardrails>
