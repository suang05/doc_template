# Playbook 03 — Document Rendering Engines, Pipelines A/B/C & Thai Typography

<scope>
DocumentId: playbook-03-rendering-and-pipelines
Role: Execution guide for Pipelines A/B/C, `IDocumentSynthesizer`, `IDataBindingEngine`, `IRenderEngine` strategies, `HybridSpoolStream`, Spool-Before-Commit, Two-Stage variable resolution, Thai typography, and rendering security sandboxes.
CompanionContracts: `../contracts/domain-model-and-schema.md`, `../contracts/config-and-env.md`
</scope>

---

## 1. The 3 Execution Pipelines & NFR Resource Budgets

| Pipeline | Endpoint | Persistence & Storage | Idempotency / Scope | Response |
|---|---|---|---|---|
| **A: Sync Single** | `POST /api/v1/documents` | Spool -> MinIO upload -> `< 5 ms` Tx2 (`Document`, `DocumentVersion`, `GenerationLog`, `IdempotencyRecord`, `Outbox`) | `Idempotency-Key` required; `rendering` bulkhead | `201 Created` + `ApiResponse<GenerateDocumentDto>` |
| **B: Stateless Preview** | `POST /api/v1/documents/preview` | **100% Ephemeral:** zero DB writes, zero MinIO uploads, zero `GenerationLog` | No `Idempotency-Key`; allowed for `ReadOnly` keys | `200 OK` + `FileStreamResult` (`inline`) |
| **C: Async Batch** | `POST /api/v1/document-jobs` | Enqueues `DocumentJob` + 1..500 `DocumentJobItem` in `< 10 ms`; Worker renders, zips `archive.zip` + `manifest.json`, triggers Outbox Webhook/Email | `Idempotency-Key` required on `POST`; `:cancel`/`:retry` exempt from `If-Match` | `202 Accepted` + `Location` + `Retry-After: 2` |

- **Hard Resource Budgets:** Latency P95: Pipeline A `<= 1,500 ms` (P99 `<= 3,000 ms`), Pipeline B `<= 800 ms`, Pipeline C Enqueue `<= 50 ms`; DB Tx hold `<= 5 ms`; RAM stream ceiling `64 KB`; Template upload `<= 20 MB` compressed / `<= 50 MB` uncompressed; JSON body `<= 5 MB` / depth `<= 16`; Batch `<= 500` items; Availability `>= 99.9%`.

---

## 2. Multi-Format Conversion Matrix, `IDocumentSynthesizer` & Strategy Factory

| Source `TemplateFormat` | Permitted `OutputFormat` | `IDocumentSynthesizer` Execution Flow |
|---|---|---|
| `Html` (Scriban + CSS3 Paged Media) | `Pdf`, `Html` | In-process `Scriban` AST evaluation with `RenderProfile` -> Gotenberg 8 Chromium (`/forms/chromium/convert/html`). |
| `Docx` (Word OpenXML) | `Docx`, `Pdf` | In-process `OpenXml` tag binding into `HybridSpoolStream` -> return `.docx` OR pipe stream to Gotenberg 8 LibreOffice (`/forms/libreoffice/convert`) for `Pdf`. |
| `Xlsx` (Excel ClosedXML) | `Xlsx`, `Pdf`, `Csv` | In-process `ClosedXml` range/formula expansion -> return `.xlsx`, export sheet 1 to `.csv`, OR pipe stream to Gotenberg 8 LibreOffice for `Pdf`. |

```csharp
public sealed record SynthesizedArtifact(string StorageKey, long FileSizeBytes, string Sha256Hex, int RenderDurationMs);

public interface IDocumentSynthesizer
{
    Task<SynthesizedArtifact> SynthesizeAndUploadAsync(
        TenantId tenantId, PublishedTemplateManifest manifest,
        ReadOnlyMemory<byte> boundDataUtf8, OutputFormat outputFormat, CancellationToken ct);
}

public sealed class RenderEngineFactory(IEnumerable<IRenderEngine> engines) : IRenderEngineFactory
{
    private readonly FrozenDictionary<TemplateFormat, IRenderEngine> _engines =
        engines.ToFrozenDictionary(e => e.SupportedFormat); // O(1) lock-free lookup

    public IRenderEngine GetEngine(TemplateFormat format) =>
        _engines.TryGetValue(format, out var engine)
            ? engine
            : throw new DomainValidationException($"Unsupported format '{format.Name}'.", ErrorCodes.UnsupportedFormat); // 422
}
```

---

## 3. Bounded Pooled Memory (`HybridSpoolStream`), Spool-Before-Commit & Audit Cutoff

```mermaid
sequenceDiagram
    participant Handler as CommandHandler / Synthesizer
    participant Engine as RenderEngine / Gotenberg 8
    participant Spool as HybridSpoolStream (64KB RAM / Temp Disk)
    participant Minio as MinIO S3
    participant Pg as PostgreSQL (IUnitOfWork)

    Handler->>Engine: 1. Render stream (ResponseHeadersRead)
    Engine-->>Spool: 2. Stream chunks (64KB ArrayPool + incremental SHA-256)
    Spool->>Minio: 3. Rewind & upload doc (+ GZip audit payload if > 16 KB) outside DB tx
    Handler->>Pg: 4. CommitAsync (< 5ms): Document + GenerationLog + Idempotency(Completed) + Outbox
    alt DB Commit Fails
        Handler->>Minio: 5. Compensating DeleteAsync(storageKey, CancellationToken.None)
    end
```

- **Zero-LOH Streaming (`< 85 KB` threshold):** All binary I/O uses `65_536`-byte (`64 KB`) buffers from `ArrayPool<byte>.Shared` and `HybridSpoolStream` (RAM `<= 64 KB`, spills `> 64 KB` to `FileOptions.DeleteOnClose` temp file), computing `FileSizeBytes` and incremental `SHA-256` in a single pass. Copy via `await src.CopyToAsync(dst, 65_536, ct)`.
- **Audit Payload 16 KB UTF-8 Cutoff:** Measure `variablesUtf8.Length`: `<= 16_384` bytes -> inline `generation_logs.payload_inline_json`; `> 16_384` bytes -> GZip-upload to `tenants/{tenantId}/audit-payloads/{yyyy}/{MM}/{logId}.json.gz` **before** Tx2 and store `payload_storage_key`.
- **Stream Disposal Ownership:** Use `await using var spool = new HybridSpoolStream();` locally. **NEVER** `await using` a stream returned to `Controller.File(stream, ...)` — `FileStreamResult` owns disposal (wrap upstream HTTP streams in `ResponseDisposingStream`).

---

## 4. Hybrid Data-Binding & Two-Stage Variable Resolution (`IDataBindingEngine`)

- **3 Binding Modes:** (1) **Push-Only** (caller `variables` JSON only), (2) **Pull-Only** (`datasetParams` -> `TemplateVersion.DatasetBindings` via `IDatasetExecutionPort`), (3) **Hybrid Merge** (caller `variables` merged with bound `datasets.{alias}`).
- **Zero-Boxing DOM:** Parse `ReadOnlyMemory<byte> VariablesUtf8` via `using var doc = JsonDocument.Parse(variablesUtf8)` or `Utf8JsonReader` — never deserialize into `Dictionary<string, object>` or `dynamic`.

| Stage | Scenario | Deterministic System Behavior | Error Code (HTTP) |
|---|---|---|---|
| **1: Publish AST Audit** | Template references `{{ customer.citty }}` not declared in `VariableSchema` or `DatasetBindings`. | Static AST audit rejects publish immediately. | `UNDECLARED_TEMPLATE_VARIABLE` (`422`, `/variableSchema`) |
| **2A: Render Required** | Required non-nullable field in `VariableSchema` omitted or `null`. | `JsonSchema.Net` Draft 2020-12 rejects pre-render. | `SCHEMA_VALIDATION_FAILED` (`422`, `/variables/...`) |
| **2B: Render Optional** | Optional or `type: ["string","null"]` field omitted or `null`. | Coalesce cleanly (including local `$ref`/`$defs` & `allOf` defaults): schema `"default"` -> pipe `\| default: "-"` -> `""`. | Succeeds (`200`/`201`/`202`) |
| **2C: Pipeline B Preview** | Ad-hoc live preview references undefined root variable. | `Scriban.TemplateContext.StrictVariables = true` (Pipeline B Preview only) gives instant typo feedback. | `UNDEFINED_VARIABLE_IN_PREVIEW` (`422`) |

---

## 5. Universal Filters, `RenderProfile` & Thai Enterprise Typography

- **Unified Filter Library (HTML/DOCX/XLSX):**
  - Aggregations (`decimal`-exact): `sum(prop)`, `avg(prop)`, `min(prop)`, `max(prop)`, `count()`, `group_by(prop)`.
  - Formatting: `format_date(pattern, locale?, tz?)`, `format_number(decimals?, locale?)`, `format_currency(code, locale?)`, `number_to_words(locale?)`, `baht_text()` (`1250.50m` -> `"หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์"`).
  - Media: `qrcode(sizePx?)` and `barcode(symbology, w?, h?)` generating in-memory SVG/PNG data URIs (zero network calls).
- **`RenderProfile` JSONB Contract:** `PageSize` (`A4`/`A3`/`Letter`/`Legal`/`CustomMm`), `Orientation` (`Portrait`/`Landscape`), `MarginsMm`, `HeaderHtml`/`FooterHtml` (`pageNumber`/`totalPages`), `DefaultLocale` (`th-TH`/`en-US`), `DefaultTimeZone` (`Asia/Bangkok`/`UTC`). Reserved non-breaking future extensions on `RenderProfile`: `Watermark` and `PDF/A-3b` (e-Tax Invoice compliance).
- **Thai Enterprise Typography Standards:**
  1. **Unicode `NFC` Normalization:** Apply `.Normalize(NormalizationForm.FormC)` to all bound strings and template text inside `IDataBindingEngine` (prevents floating/overlapping tone marks and broken Sara Am `ำ` ligatures).
  2. **Offline Fonts:** Pre-bundle Google Fonts (`Sarabun` default, `Noto Sans Thai`, `Noto Serif Thai`, `IBM Plex Sans Thai`, `Noto Sans`, `Noto Sans CJK`) in Gotenberg/Worker images (`/usr/share/fonts/truetype/`); cache tenant MinIO custom fonts at `/tmp/smk-font-cache/{sha256Hex}.{ext}` and attach via multipart/`@font-face`.
  3. **Thai CSS & Paged Media:** Set `<html lang="th">` (activates Chromium ICU Thai word-breaker), `line-height: 1.45; word-break: normal; overflow-wrap: break-word; letter-spacing: normal !important; font-kerning: normal;` (non-zero `letter-spacing` breaks Thai vowels), and `thead { display: table-header-group; }`.

---

## 6. Document-Engine Security Sandbox & Vetted Library Matrix

- **OpenXML Zip-Bomb & XXE Guard:** Enforce `<= 20 MB` compressed, `<= 50 MB` uncompressed, compression ratio `<= 100:1`, `<= 1,000` zip entries, and `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }`.
- **Scriban Sandbox & Office Block Grammar:** Always set `LoopLimit = 10_000`, `RecursiveLimit = 64`, exposing pure data DTOs via `ScriptObject` only (zero CLR `System.*` types or I/O delegates). Enable `StrictVariables = true` strictly for Pipeline B Preview (`§4` Stage 2C); Pipelines A/C rely on Stage 1 Publish AST Audit + Stage 2A Draft 2020-12 JSON Schema so Stage 2B optional/null coalescing succeeds. DOCX/XLSX block loops (`{{ for x in items }}...{{ end }}`) track nested control-tag depth (`if`/`for`/`case`/`while` vs `end`), and XLSX row cloning preserves non-text cell values (numbers, formulas, booleans, dates).
- **Approved Permissive-License Libraries (Zero `System.Drawing` / `libgdiplus`):**
  - QR/Barcodes: `QRCoder` (`SvgQRCode`/`PngByteQRCode`, MIT), `ZXing.Net` (Apache-2.0, SVG/raw bytes).
  - Office/HTML/Schema/PDF-Test: `DocumentFormat.OpenXml` (MIT), `ClosedXML` (MIT), `Scriban` (BSD-2), `JsonSchema.Net` (MIT), `UglyToad.PdfPig` (Apache-2.0).
  - **Banned:** `System.Drawing.Common`, `EPPlus` v5+, `iText7`/`iTextSharp` (AGPL), `Aspose`/`Spire`/`GemBox`, `RazorEngine`, `Newtonsoft.Json`.
