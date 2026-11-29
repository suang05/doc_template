# ADR-0005: Multi-Engine Rendering, Bounded 64 KB Spooling & Spool-Before-Commit

## Status
Accepted (Amended)

## Context
The platform generates PDF, DOCX, XLSX, CSV, and HTML outputs with strict multi-locale and Thai typographic fidelity (Unicode NFC, `Sarabun` / `Noto Sans Thai`, `baht_text`). Buffering rendered files in `byte[]` or `MemoryStream.ToArray()` triggers Large Object Heap (`>= 85 KB`) allocations and GC pauses, while holding PostgreSQL transactions open across 1-5s Gotenberg/MinIO I/O exhausts connection pools.

## Decision
1. **Strategy + `FrozenDictionary` Factory & Two-Stage Office-to-PDF:**
   - Encapsulate engines behind `IRenderEngine` (`HtmlRenderEngine` -> Scriban AST + Gotenberg 8 Chromium `/forms/chromium/convert/html` on zero-egress `gotenberg-net` with JS disabled; `DocxRenderEngine` -> OpenXML with `DtdProcessing.Prohibit`; `XlsxRenderEngine` -> ClosedXML) resolved in O(1) via `RenderEngineFactory`.
   - Support Carbone-parity **Two-Stage Office-to-PDF**: bind `.docx`/`.xlsx` into a `HybridSpoolStream`, then pipe to Gotenberg 8 LibreOffice (`/forms/libreoffice/convert`) when `OutputFormat.Pdf` is requested.
   - Store page/locale settings in `TemplateVersion.RenderProfile` (`jsonb`). Pre-bundle open-source Google Fonts (`Sarabun` default, `Noto Sans Thai`, `Noto Serif Thai`, `IBM Plex Sans Thai`, `Noto Sans`) in containers; cache tenant MinIO `Font` assets locally by `Sha256Hex`.
2. **Bounded Pooled Memory (`HybridSpoolStream`, Zero-LOH):**
   - Stream all binaries using `65_536`-byte (64 KB) `ArrayPool<byte>.Shared` buffers or `HybridSpoolStream` (RAM `<= 64 KB`, spills `> 64 KB` to `FileOptions.DeleteOnClose` temp file), computing `FileSizeBytes` and `SHA-256` in transit. Ban `MemoryStream.ToArray()` and `File.ReadAllBytes*()`.
3. **Spool-Before-Commit & Compensating Cleanup:**
   - **Pipelines A & C:** Render to `HybridSpoolStream`, upload output (and `> 16 KB` GZip audit payload) to MinIO **before** opening a DB transaction. Commit metadata + Outbox + Idempotency in a single `< 5 ms` `IUnitOfWork.CommitAsync(ct)` transaction; execute best-effort compensating MinIO delete (`CancellationToken.None`) if commit fails.
   - **Pipeline B (Stateless Preview):** Stream directly to `FileStreamResult` with zero DB or MinIO persistence.

## Consequences
- **Positive:** Flat RAM profile regardless of document size; `< 5 ms` DB transactions; Carbone-parity multi-format conversion.
- **Negative / Trade-offs:** Containers require `/tmp` disk quota for spilled streams and local font cache.

## Enforcement
- `BannedSymbols.txt` blocking `MemoryStream.ToArray` and `File.ReadAllBytes*`; `ArchitectureFirewallTests` verifying zero `byte[]` signatures on streaming ports.
