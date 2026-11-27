# ADR-0005: Multi-Engine Document Rendering, Bounded Memory Pooling, and Spool-Before-Commit

## Status
Accepted

## Context
The platform synthesizes PDF, DOCX, and XLSX documents from HTML, Word, and Excel templates with strict Thai typographic fidelity (Sarabun font, Buddhist Era `+543` in rendered output, Thai Baht text). Buffering rendered files in `byte[]` or `MemoryStream.ToArray()` allocates on the .NET Large Object Heap (LOH $\ge 85,000$ bytes), causing severe GC pauses and OutOfMemory crashes under concurrent batch load. Additionally, holding PostgreSQL transactions open while waiting for Gotenberg or MinIO I/O (1–5 seconds) exhausts database connection pools.

## Decision
1. **Strategy + Factory Multi-Engine Rendering:**
   - Encapsulate format engines behind `IRenderEngine` (`HtmlTemplateEngine` $\rightarrow$ Gotenberg 8 Chromium on isolated internal network with JS & outbound egress disabled; `DocxTemplateEngine` $\rightarrow$ OpenXML with DTD prohibited; `ExcelTemplateEngine` $\rightarrow$ ClosedXML) resolved in $O(1)$ via `RenderEngineFactory` (`FrozenDictionary`).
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
