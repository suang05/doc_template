# ADR-0005: Multi-Engine Document Rendering, Bounded Memory Pooling, and Spool-Before-Commit

## Status
Accepted

## Context
The platform synthesizes PDF, DOCX, and XLSX documents from HTML, Word, and Excel templates with strict Thai typographic fidelity (Sarabun font, Buddhist Era `+543` in rendered output, Thai Baht text). Buffering rendered files in `byte[]` or `MemoryStream.ToArray()` allocates on the .NET Large Object Heap (LOH $\ge 85,000$ bytes), causing severe GC pauses and OutOfMemory crashes under concurrent batch load. Additionally, holding PostgreSQL transactions open while waiting for Gotenberg or MinIO I/O (1–5 seconds) exhausts database connection pools.

## Decision
1. **Strategy + Factory Multi-Engine Rendering & Cross-Format Office-to-PDF Conversion:**
   - Encapsulate format engines behind in-process `IRenderEngine` (`HtmlRenderEngine` $\rightarrow$ Scriban AST + Gotenberg 8 Chromium `/forms/chromium/convert/html` on isolated internal network with JS & outbound egress disabled; `DocxRenderEngine` $\rightarrow$ OpenXML with DTD prohibited; `XlsxRenderEngine` $\rightarrow$ ClosedXML) resolved in $O(1)$ via `RenderEngineFactory` (`FrozenDictionary`).
   - Support Carbone-parity **Two-Stage Office-to-PDF Conversion**: when a `.docx` or `.xlsx` template is requested with `OutputFormat.Pdf`, `IDocumentSynthesizer` binds data via OpenXML/ClosedXML into a `HybridSpoolStream` and pipes the populated stream to Gotenberg 8's LibreOffice microservice endpoint (`/forms/libreoffice/convert`).
   - Store page layout settings in `TemplateVersion.RenderProfile` (`jsonb`: `PageSize`, `Orientation` Portrait/Landscape, `MarginsMm`, `HeaderHtml`/`FooterHtml`, `DefaultLocale`, `DefaultTimeZone`). Advanced post-processing options (`Watermark` and `PDF/A-3b` e-Tax Invoice compliance) are reserved as a future phase extension on the `RenderProfile` JSONB contract.
   - Pre-bundle open-source Google Fonts (`Sarabun` as default, `Noto Sans Thai`, `Noto Serif Thai`, `IBM Plex Sans Thai`, `Noto Sans`) inside the Gotenberg/Worker container images, and load tenant-uploaded custom fonts (`Font` aggregate) from MinIO (`tenants/{tenantId}/fonts/...`) with local `Sha256Hex` disk caching.
2. **Bounded Pooled Memory & `HybridSpoolStream` (Zero-LOH Policy):**
   - All streaming I/O must use `65_536`-byte (`64 KB`) buffers rented from `ArrayPool<byte>.Shared`, `RecyclableMemoryStream`, or `HybridSpoolStream` (buffers $\le 64\text{ KB}$ in pooled RAM; spills payloads $> 64\text{ KB}$ to a temporary disk `FileStream` with `FileOptions.DeleteOnClose`).
   - `MemoryStream.ToArray()`, `File.ReadAllBytes()`, and `File.ReadAllBytesAsync()` are strictly banned in production code.
3. **3-Tier Spool-Before-Commit & Gateway Egress Streaming:**
   - **Pipeline A (Sync) & Pipeline C (Async):** Render output into `HybridSpoolStream` (computing exact `FileSizeBytes` and `SHA-256` in transit) and upload to MinIO Object Storage **before** opening a database transaction.
   - Open a micro-transaction ($< 5\text{ ms}$) via `IUnitOfWork.CommitAsync(ct)` only at the end to persist `Document`, `GenerationLog`, `IdempotencyRecord`, and `OutboxMessage`. If the DB commit fails, execute compensating orphan deletion on MinIO.
   - **Pipeline B (Stateless Preview):** Stream directly from the render engine to the HTTP response (`FileStreamResult`) with zero DB or MinIO persistence.

## Consequences
- **Positive:** Predictable, flat RAM utilization regardless of document size; database transactions remain under 5 ms, preventing connection pool starvation.
- **Negative / Trade-offs:** Container `/tmp` mount must have sufficient disk quota for temporary spilled streams above 64 KB.

## Enforcement
- `BannedSymbols.txt` blocking `MemoryStream.ToArray` and `File.ReadAllBytes*`
- `NetArchTest` verifying streaming ports (`IRenderEngine`, `IPdfRenderer`, `IStoragePort`) return `Stream` and never `byte[]`
