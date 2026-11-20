# [MECH-002]: document_rendering_mechanics.md — Rendering Engines, OpenXML & Thai Formatting SSoT

<context>
Category: 03_specialized_mechanics
Domain: Document Rendering Engine, Template Manifest SSoT & Thai Typography
SoleResponsibilities:
  - Polymorphic Render Engine Factory (`IRenderEngineFactory`) and Gotenberg Chromium PDF synthesis
  - Template Version Manifest SSoT (`TemplateVersion.MappingsSnapshot` immutable runtime deserialization)
  - Direct pipeline DataBinding integration (`IDataBindingEngine`) and Unified Preview Gateway execution
  - Open/Closed linguistic localization strategy (`ILocalizedDataFormatter`, `ThaiDataFormatter`, BE +543, Baht text, Sarabun font)
  - OpenXML DrawingML graphic ID normalization and ClosedXML A4 fit-to-page automation
Target: `backend-v2/` (`SmkDoc.Infrastructure/Engines/`, `SmkDoc.Infrastructure/Pdf/`, `SmkDoc.Application/Modules/Rendering/`, `SmkDoc.Application/Modules/DataBinding/`)
Signal: [ARCH_EVOLUTION_RENDERING]
</context>

---

## 1. Level 1: Document Rendering Invariants Matrix

### 1.1 Architectural Wiring & Rendering Contracts
| Direction | Upstream Origin | Current Role (Document Synthesis Core) | Downstream Destination |
|---|---|---|---|
| **Render Request** | Application UseCase (`GenerateDocumentUseCase`)| Resolves polymorphic engine via factory | `IRenderEngine` Implementation |
| **Data Binding** | Raw JSON Payload + Version Manifest | Binds external datasets & transforms data | `IDataBindingEngine` |
| **Data Enrichment**| Bound Data JSON | Applies localized formatting (BE +543, currency words) | Strategy `ILocalizedDataFormatter` |
| **HTML / Chromium**| HTML Template + CSS + Google Fonts | Synthesizes PDF via Gotenberg 8 | Gotenberg HTTP Microservice |
| **DOCX Synthesis** | OpenXML Document Package | Fixes DrawingML `nvPr.Id` graphic IDs via document-scoped generator | Native Word Document Stream |
| **XLSX Synthesis** | ClosedXML Workbook Package | Configures A4 portrait 1-page fit | Native Excel Document Stream |
| **Streaming Egress**| Engine Render Result | Direct Stream pass-through with bounded buffer | HTTP Wire Response (`Response.Body`) |
| **Storage Egress** | MinIO S3 Object Store | Server-side reverse-proxy streaming via Gateway | Client Download (Zero 307 Redirects) |

### 1.2 Affirmative Document Rendering Invariants
| Rendering Architectural Concern | Affirmative Rendering Invariant (Positive SSoT Law) | Boundary Vector |
|---|---|---|
| **Bounded, Pooled Memory & Spool-Before-Commit** | Render and PDF contracts expose pure `Task<Stream>` types. Output streams are piped with bounded `65_536`-byte (`64 KB`) pooled buffers (`ArrayPool<byte>`), dry-run validations drain to `Stream.Null`, and seekable packages / Pipeline A outputs use `HybridSpoolStream` (`<= 64 KB` pooled `ArrayPool<byte>` in RAM; `> 64 KB` spills to a `DeleteOnClose` temp `FileStream` capped by `MaxArtifactSizeBytes`) or `RecyclableMemoryStream`. Unbounded `new MemoryStream()` or multi-MB `byte[]` arrays are prohibited. | Memory & GC Boundary |
| **Template Manifest SSoT** | Runtime document generation strictly deserializes the immutable version manifest (`TemplateVersion.MappingsSnapshot`), throwing `BusinessRuleViolationException` (`TEMPLATE_SNAPSHOT_MISSING`) if missing and never falling back to mutable relational `field_mappings` tables. Version creation workflows (`CreateTemplate`, `SaveTemplateHtml`, `CommitTemplateDraft`) must guarantee non-null frozen `MappingsSnapshot` persistence. | Data Binding Boundary |
| **Unified Preview Gateway** | Live preview requests (Monaco raw HTML, RAM-cached template drafts, template slug, or template UUID) route exclusively through the unified `PreviewDocumentUseCase` with fail-fast JSON Schema Draft-07 validation. Duplicate preview use cases are prohibited. | Preview Perimeter |
| **Polymorphic Engine Resolution**| Document synthesis resolves engines dynamically via `IRenderEngineFactory.GetEngine(engineType)` using an immutable `FrozenDictionary`. Hardcoded switch/if-else branching is prohibited. | Engine Extensibility |
| **Storage Perimeter Isolation** | Generated documents and templates stream server-side through the API Gateway (`FileStreamResult` via `File(stream, contentType, fileDownloadName)`). Emitting HTTP 307 redirects or raw internal MinIO URLs to clients is prohibited. | Network Perimeter |
| **3-Pipeline Rendering Architecture** | Rendering is partitioned into **Pipeline A** (Synchronous single-document generation via `POST /api/v1/documents` with `Idempotency-Key` and Spool-Before-Commit), **Pipeline B** (Stateless live preview via `POST /api/v1/documents/preview`), and **Pipeline C** (Asynchronous batch queue via `POST /api/v1/document-jobs`, `202 Accepted` + `Location: /api/v1/document-jobs/{id}` + `Retry-After`, persisted in PostgreSQL `document_jobs` with `FOR UPDATE SKIP LOCKED` and drained by `DocumentJobWorker` with `MaxDegreeOfParallelism = 4`). | Workload Partitioning |
| **Chromium Pod Protection** | Document rendering endpoints enforce the dedicated `rendering` rate-limiting policy (30 req/min per tenant + concurrency bulkhead) returning RFC 9457 ProblemDetails (`429 Too Many Requests` + `Retry-After`). | Service Resilience |
| **OpenXML Graphic Frame IDs** | All OpenXML drawing elements are intercepted via document-scoped `IDrawingMlIdGenerator` to enforce explicit positive non-zero integers ($\ge 1$) for `nvPr.Id`. Prohibit global static mutable counters or zero/duplicate graphic IDs. | Document Integrity |
| **Excel Print-Width Clamping** | All ClosedXML spreadsheet worksheets apply A4 portrait fit: `worksheet.PageSetup.FitToPages(1, 0)` and `AdjustToContents()`. Horizontal content clipping is prohibited. | Spreadsheet Geometry |
| **Linguistic Localization Determinism** | Thai Buddhist Era calendar conversion (+543 years), Baht text currency, and international formatting execute exclusively through injectable `ILocalizedDataFormatter` strategies (default: `ThaiDataFormatter` for `th-TH`). Inline date math in templates is prohibited. | Linguistic Determinism |
| **Thai Font Injection** | HTML render templates inject local/embedded Sarabun font declarations via `HtmlLayoutProcessor` (with Chromium outbound network egress disabled) to guarantee accurate tone mark positioning in headless Chromium. | Font Rendering |
| **Ephemeral Storage Purging** | Expired MinIO document outputs in `StorageBuckets.Outputs` are purged on a background schedule via `DocumentRetentionWorker` using `TimeProvider.GetUtcNow()`. | Storage Lifecycle |
| **Pure Payload Ingestion** | JSON payloads are validated against JSON Schema Draft-07 fail-fast during generation without mutating payload data or duplicating validation endpoints. | Ingestion Pipeline |
| **Asynchronous Streaming IO** | All rendering, network piping, and storage interactions execute 100% asynchronously with required forwarded `CancellationToken ct`. Synchronous blocking (`.Result`, `.Wait()`) is prohibited. | Concurrency Safety |

---

## 2. Level 2: Core Rendering SSoT ASTs & Cognitive Rendering Engine

### 2.1 Engineering Rationale & Architectural Decisions
* **Why 3-Pipeline Rendering Architecture (Pipeline A / B / C):** Live preview in Monaco Studio (Pipeline B) requires sub-second stateless turnaround returning a binary stream directly (`200 OK`). Synchronous single-document generation (Pipeline A) spools to `HybridSpoolStream`, uploads the artifact to MinIO with a 24-hour retention TTL (`DocumentRetentionWorker`), commits generation/audit metadata in PostgreSQL, and returns `201 Created` `ApiResponse<GenerateDocumentResultDto>` containing the Gateway stream URL (`/api/v1/generation-logs/{generationId}/artifact/file`), which clients fetch cleanly via `DocumentArtifactController` (`FileStreamResult`). High-volume ERP batch generation (Pipeline C, e.g. 5,000 invoices at month-end) is persisted in PostgreSQL `document_jobs` (`202 Accepted` + `Location: /api/v1/document-jobs/{id}`) and claimed via `FOR UPDATE SKIP LOCKED` by `DocumentJobWorker` pods at a bounded concurrency matched to Gotenberg capacity.
* **Why Banning HTTP 307 Redirects to Internal MinIO:** MinIO operates inside an internal container network (`http://minio:9000`). Emitting a 307 redirect exposes private infrastructure endpoints to outside clients, breaks corporate firewalls, and leaks storage topology. Streaming through the API gateway enforces Zero-Trust isolation.
* **Why Bounded 64 KB (`65_536`-Byte) Pooled Buffers & `HybridSpoolStream`:** The .NET runtime allocates objects $\ge 85,000$ bytes on the Large Object Heap (LOH). Continuous multi-MB PDF buffering in `new MemoryStream()` or `byte[]` produces severe LOH fragmentation and Gen 2 GC stalls. Streaming with `65_536`-byte buffers rented from `ArrayPool<byte>` and spooling seekable OpenXML/ClosedXML packages or Pipeline A outputs via `HybridSpoolStream` (`<= 64 KB` pooled `ArrayPool<byte>` in RAM, spilling to a `DeleteOnClose` temp `FileStream` above `64 KB`) or `RecyclableMemoryStream` keeps memory strictly bounded.
* **Why Polymorphic Engine Factory with FrozenDictionary:** Using `IRenderEngineFactory` with `FrozenDictionary<RenderEngineType, IRenderEngine>` provides $O(1)$ zero-allocation engine lookup while honoring the Open/Closed Principle.
* **Why OpenXML DrawingML Graphic Frame Non-Zero IDs:** Microsoft Word strictly rejects OpenXML packages where image or chart graphic frame IDs are `0` or duplicated, triggering file corruption warnings. Scoping sequential ID generation per document render session guarantees ECMA-376 compliance while preserving stateless horizontal scalability.
* **Why Pluggable Linguistic Localization Strategy:** Thai Buddhist Era dates, Baht text, and international formatting require specialized grammatical rules; isolating formatters behind `ILocalizedDataFormatter` ensures 100% deterministic outputs across formats while honoring the Open/Closed Principle for global enterprise expansion.
* **Why Template Version Manifest over Relational Field Mappings in Runtime:** If the runtime engine queries the mutable `field_mappings` table, edits made in authoring or draft rollback sessions immediately alter the output of previously published versions. Freezing mappings into `TemplateVersion.MappingsSnapshot` at commit/publish time (and failing fast if missing) guarantees 100% deterministic reproducibility.
* **Why PostgreSQL `FOR UPDATE SKIP LOCKED` over External Queue Brokers for Pipeline C:** Storing `document_jobs` and `document_job_items` in PostgreSQL allows job creation, idempotency recording, and Transactional Outbox events to commit atomically in the same ACID transaction without introducing cross-broker dual-write failure modes. Worker pods claim batches via `FOR UPDATE SKIP LOCKED` with lease heartbeats (`locked_until`), reclaiming stalled jobs automatically on worker crash.

### 2.2 Proactive Rendering Guards
```yaml
MemoryStreamProhibitionGuard:
  Invariant: "Render engines and controllers must never buffer document outputs in unbounded MemoryStream or byte[]."
  ActionOnViolation: "Enforce live Stream pass-through with bounded 65_536-byte buffers or HybridSpoolStream."

MinioRedirectProhibitionGuard:
  Invariant: "Controllers must never return HTTP 307 redirects to internal MinIO instances."
  ActionOnViolation: "Stream binary content directly through gateway using File(stream, contentType, fileDownloadName)."

OpenXmlZeroIdGuard:
  Invariant: "OpenXML NonVisualDrawingProperties.Id must not be 0, null, or shared globally across requests."
  ActionOnViolation: "Invoke drawingMlIdGenerator.EnsureNonZeroGraphicFrameId(nvPr) using document-scoped generator."

ExcelPrintFitGuard:
  Invariant: "ClosedXML worksheets must fit horizontally on a single page."
  ActionOnViolation: "Call worksheet.PageSetup.FitToPages(1, 0) and AdjustToContents()."

LinguisticFormattingGuard:
  Invariant: "Templates must not perform inline date math or currency conversions."
  ActionOnViolation: "Route transformations through injectable ILocalizedDataFormatter strategy."
```

### 2.3 Polymorphic Rendering Engine Strategy Contracts
```csharp
public interface IRenderEngine
{
    RenderEngineType EngineType { get; }
    Task<Stream> RenderStreamAsync(
        Stream templateStream,
        string inputDataJson,
        OutputFormat outputFormat,
        CancellationToken ct);
}

public interface IRenderEngineFactory
{
    IRenderEngine GetEngine(RenderEngineType engineType);
}
```

### 2.4 Handlebars Authoritative Helpers Catalog
| Helper Name | Usage in Template | Output Description |
|---|---|---|
| `thai_date` | `{{thai_date date_field}}` | Formats date into Buddhist Era (e.g. `21 ตุลาคม 2569`) |
| `thai_baht_text` | `{{thai_baht_text amount}}` | Converts decimal to Thai Baht text (e.g. `หนึ่งพันสองร้อยบาทถ้วน`) |
| `format_number` | `{{format_number amount 2}}` | Formats number with commas and decimal places (`1,200.00`) |
| `format_phone` | `{{format_phone phone}}` | Formats 10-digit phone number (`081-234-5678`) |
| `format_id_card` | `{{format_id_card id_card}}` | Formats 13-digit Thai National ID (`1-2345-67890-12-3`) |
| `eq` | `{{#if (eq status "Published")}}` | Equality comparator helper |
| `neq` | `{{#if (neq status "Draft")}}` | Inequality comparator helper |
| `lookup` | `{{lookup items @index}}` | Dynamic dictionary or array lookup helper |

---

## 3. Level 3: Canonical Working Archetypes (Surgical AST Recipes)

### 3.1 Pipeline A: Synchronous Document Generation & Spool-Before-Commit Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-001]:
* Canonical UseCase: `SmkDoc.Application.Modules.Rendering.Documents.Commands.GenerateDocument.GenerateDocumentUseCase`
* Invariant 1: **Spool-Before-Commit Pattern**: Engine renders stream -> spooled via `HybridSpoolStream` (64 KB pooled chunks) -> uploaded to MinIO -> single fast `< 5 ms` database transaction commits generation log and outbox messages.
* Invariant 2: Returns HTTP 201 Created `ApiResponse<GenerateDocumentResultDto>` with Gateway stream download path `/api/v1/generation-logs/{generationId}/artifact/file` (served by `DocumentArtifactController`). Never emits HTTP 307 redirects to internal MinIO.
* Invariant 3: Compensating storage deletion cleans up uploaded MinIO artifacts if database commit fails.

```mermaid
sequenceDiagram
    participant Client
    participant UseCase as GenerateDocumentUseCase
    participant DB as DataBindingEngine
    participant Engine as IRenderEngine
    participant Spool as HybridSpoolStream
    participant S3 as MinIO (Outputs)
    participant UoW as IUnitOfWork (PostgreSQL)

    Client->>UseCase: POST /api/v1/documents (Idempotency-Key)
    UseCase->>DB: BindAndValidateAsync(template, version, payload)
    UseCase->>Engine: RenderStreamAsync(templateStream, dataJson, format)
    Engine-->>Spool: Pipe raw output stream (<=64KB RAM, >64KB temp file)
    UseCase->>S3: UploadAsync(spooled.ContentStream)
    UseCase->>UoW: CommitAsync(ct) [Single < 5ms DB commit]
    UseCase-->>Client: 201 Created (Gateway artifact stream URL)
```

### 3.2 Pipeline B: Stateless Live Preview Gateway Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-002]:
* Canonical UseCase: `SmkDoc.Application.Modules.Rendering.Documents.Queries.PreviewDocument.PreviewDocumentUseCase`
* Invariant 1: 100% ephemeral stream return (`application/pdf`) with `inline` disposition.
* Invariant 2: Zero persistence — NEVER writes to database, NEVER logs to audit tables, NEVER uploads to MinIO.
* Invariant 3: Supports 4 unified resolution paths: Monaco editor raw HTML, RAM-cached Template Draft ID, published template by Slug, or published template by UUID.

### 3.3 Template Version Manifest SSoT & Data Binding Engine Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-003]:
* Canonical Engine: `SmkDoc.Application.Modules.DataBinding.Services.DataBindingEngine`
* Invariant 1: Deserializes the immutable `TemplateVersion.MappingsSnapshot` manifest. Fails fast with `BusinessRuleViolationException` (`TEMPLATE_SNAPSHOT_MISSING`) if missing.
* Invariant 2: Mutable `field_mappings` relational table is NEVER queried during document generation runtime.
* Invariant 3: External SQL datasets execute in parallel via `Parallel.ForEachAsync` (`MaxDegreeOfParallelism = 4`).
* Invariant 4: Validates payload fail-fast against JSON Schema Draft-07 (`SchemaValidationException` → 422).

### 3.4 Polymorphic Render Engine Factory Blueprint (`IRenderEngineFactory`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-005]:
* Canonical Factory: `SmkDoc.Infrastructure.Engines.RenderEngineFactory`
* Stores engine strategies in an immutable `FrozenDictionary<RenderEngineType, IRenderEngine>` for zero-allocation $O(1)$ dispatch:
  - `Html`: Gotenberg 8 headless Chromium microservice.
  - `Docx`: DocumentFormat.OpenXml with document-scoped graphic frame IDs.
  - `Xlsx`: ClosedXML with A4 auto-fit page setup.

### 3.5 Linguistic Localization & Thai Typography Specifications
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-006]:
* Canonical Formatter: `SmkDoc.Infrastructure.Formatting.ThaiDataFormatter`
* Invariant 1: Dates format with Buddhist Era offset (+543 years; e.g. `21 ตุลาคม 2569`). Wire JSON remains ISO 8601 Gregorian CE.
* Invariant 2: Currency format converts decimals to standardized Thai Baht text (e.g. `หนึ่งพันสองร้อยบาทถ้วน`).
* Invariant 3: Embedded Sarabun font declarations are injected by `HtmlLayoutProcessor` with Chromium outbound network egress disabled to guarantee deterministic tone-mark positioning.

### 3.6 OpenXML DrawingML & ClosedXML Print Geometry Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-007, RULE-MECH-008]:
* Canonical Utilities: `SmkDoc.Infrastructure.Engines.OpenXml.DocumentDrawingMlIdGenerator`, `SmkDoc.Infrastructure.Engines.ClosedXml.ExcelPageSetupExtensions`
* Invariant 1: OpenXML `NonVisualDrawingProperties.Id` (`nvPr.Id`) must be a positive non-zero integer ($\ge 1$) generated sequentially by a document-scoped generator conforming to ECMA-376. Application-wide static counters are strictly prohibited.
* Invariant 2: ClosedXML worksheets apply `worksheet.PageSetup.FitToPages(1, 0)` and `AdjustToContents()`, guaranteeing single-page horizontal width without column truncation.

### 3.7 Ephemeral Storage Retention & Auto-Purge Worker Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-MECH-009]:
* Canonical Worker: `SmkDoc.Infrastructure.Workers.DocumentRetentionWorker`
* Invariant: Background worker purges expired output artifacts from `StorageBuckets.Outputs` after 24 hours based on injected `TimeProvider.GetUtcNow()`.

---

## 4. Level 4: High-Salience Fatal Traps & Unified Micro-Diffs

### [TRAP-MECH-001]: Large Object Heap (LOH) Buffering
```diff
- var ms = new MemoryStream(); await stream.CopyToAsync(ms, ct); return File(ms.ToArray(), "application/pdf");
+ return File(stream, "application/pdf", "document.pdf"); // Or pipe via 65_536-byte ArrayPool chunks in HybridSpoolStream
```
*Rationale: Buffering Gotenberg binary outputs into multi-MB byte arrays forces allocations into LOH Gen 2, inducing GC stalls.*

### [TRAP-MECH-002]: OpenXML Zero Graphic Frame ID & Global Counter State
```diff
- nvPr.Id = 0; // REJECTED: Word file corruption prompt
- // or: DrawingMlIdFixer.EnsureNonZeroGraphicFrameId(nvPr); // REJECTED: Global static mutable counter
+ drawingMlIdGenerator.EnsureNonZeroGraphicFrameId(nvPr); // Scoped per document render package
```
*Rationale: Default OpenXML ID 0 or duplicates corrupt DOCX drawing XML parts, triggering repair prompts in Microsoft Word. Using an application-wide static counter violates stateless horizontal scaling and risks wraparound. Document-scoped `IDrawingMlIdGenerator` guarantees ECMA-376 compliance safely.*

### [TRAP-MECH-003]: Hardcoded Switch / If-Else Engine Selection
```diff
- if (type == RenderEngineType.Html) return new HtmlEngine(); else if (type == RenderEngineType.Docx) return new DocxEngine();
+ return engineFactory.GetEngine(engineType);
```
*Rationale: Hardcoded switch branches violate the Open/Closed Principle and prevent adding new rendering plugins via DI.*

### [TRAP-MECH-004]: Inline Linguistic Arithmetic vs Open/Closed Formatter Strategy
```diff
- "{{date.Year + 543}}"
+ "{{localized_date date}}" // Routed to ILocalizedDataFormatter strategy (ThaiDataFormatter for th-TH)
```
*Rationale: Inline arithmetic fails on edge cases and produces inconsistent date and currency strings across output formats. Hardcoding static transformers violates OCP. Route linguistic transformations through injectable `ILocalizedDataFormatter` strategies.*

### [TRAP-MECH-005]: Spreadsheets Clipping Content on Print / PDF
```diff
- worksheet.Columns().AdjustToContents(); // REJECTED: Clips on print/PDF
+ ExcelPageSetupExtensions.ApplyA4FitToWidth(worksheet);
```
*Rationale: Without `FitToPages(1, 0)`, wide tables split columns across multiple pages, breaking executive readability.*

### [TRAP-MECH-006]: HTTP 307 Redirect Leaking Internal MinIO Network URL
```diff
- return RedirectPreserveMethod("http://minio:9000/documents/doc-123.pdf");
+ var stream = await storagePort.OpenReadStreamAsync(StorageBuckets.Outputs, objectKey, ct);
+ return File(stream, "application/pdf", "doc-123.pdf");
```
*Rationale: Returning HTTP 307 redirects to internal Docker hostnames fails for external clients, violates Zero-Trust boundaries, and exposes private network infrastructure.*

### [TRAP-MECH-007]: Relational Table Querying During Versioned Runtime Execution
```diff
- var mappings = template.FieldMappings.ToList();
+ if (string.IsNullOrWhiteSpace(version.MappingsSnapshot))
+     throw new BusinessRuleViolationException("Published template version is missing an immutable MappingsSnapshot.", "TEMPLATE_SNAPSHOT_MISSING");
+ var mappings = FieldMappingSnapshotSerializer.Deserialize(template.Id, version.MappingsSnapshot, now);
```
*Rationale: Querying mutable relational `field_mappings` during document generation breaks version immutability. An author editing field mappings in the studio causes historical published versions to immediately drift and produce altered outputs. The frozen `TemplateVersion.MappingsSnapshot` is the authoritative runtime manifest.*
*Authoring Invariant: To guarantee snapshot fidelity, every version creation operation must populate non-null frozen snapshots:*
*1. `CreateTemplateUseCase`: Generates Draft-07 DataSchema, default SamplePayload, and initializes `MappingsSnapshot = "[]"`.*
*2. `SaveTemplateHtmlUseCase`: Preserves prior version's `MappingsSnapshot` (defaulting to `"[]"` if none existed) alongside inferred Draft-07 schema.*
*3. `CommitTemplateDraftUseCase`: Discovers fallback placeholders from `draft.Placeholders` if `command.Mappings` is empty, freezes `MappingsSnapshot`, and generates schema.*

### [TRAP-MECH-008]: Pass-Through Indirection Wrapper or Intermediate Pipeline in Rendering
```diff
- // Artificial intermediate render pipeline wrapper between UseCase and engines:
- public class DocumentRenderPipeline(IRenderEngineFactory f, IDataBindingEngine d, ...) : IDocumentRenderPipeline { ... }
- var renderResult = await renderPipeline.RenderAndUploadAsync(template, version, ...);
+ // Direct PEMR orchestration in GenerateDocumentUseCase connecting directly to domain engines:
+ var bound = await dataBindingEngine.BindAndValidateAsync(template, version, payload, skip, ct);
+ var rawStream = await engine.RenderStreamAsync(templateStream, bound.DataJson, format, ct);
```
*Rationale: Concrete pipeline violation of system-wide CodebaseSSoTAndDeduplicationFirewall. Intermediate pipeline classes (e.g. `DocumentRenderPipeline`) or pass-through wrappers that merely forward calls and convert DTOs split error handling across classes, obscure stack traces, and introduce artificial maintenance overhead without adding domain value. Orchestrate generation directly in `Generate{Resource}UseCase` following 4-step PEMR.*
