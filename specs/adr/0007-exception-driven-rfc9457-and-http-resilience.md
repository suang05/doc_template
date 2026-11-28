# ADR-0007: Exception-Driven RFC 9457 ProblemDetails and Standardized Outbound Resilience

## Status
Accepted

## Context
Mixing Result-pattern wrappers (`Result<T>`) with exceptions across handlers and controllers creates dual error-handling paths and verbose boilerplate. Furthermore, outbound network calls to Gotenberg, MinIO, and external Tenant SQL databases require standardized timeout, retry, circuit-breaker, and bulkhead isolation so a slow tenant database or transient rendering glitch does not cascade into platform failure.

## Decision
1. **Single Exception-Driven Error Strategy (No `Result<T>` Monad Wrapper):**
   - Domain and Application layers throw strongly-typed exceptions inheriting from `DomainException` or `AppException`, carrying a stable machine-readable `ErrorCode` (`UPPER_SNAKE_CASE`) and zero HTTP status coupling.
   - `GlobalExceptionHandler` (`IExceptionHandler` in `SmkDoc.Api`) is the **single SSoT** translating exceptions into **RFC 9457 `application/problem+json` (`ProblemDetails`)** responses enriched with `errorCode`, `traceId`, and (for `422`) a JSON Pointer `errors` array.
   - Controllers and Handlers must never catch exceptions merely to log-and-rethrow or build manual `ProblemDetails` responses.
2. **Source-Generated Structured Logging (`[LoggerMessage]`):**
   - Hot-path logging must use compile-time `[LoggerMessage]` partial methods on `ILogger<T>` with structured templates. Logging secrets, API keys, JWTs, passwords, or connection strings is strictly prohibited.
3. **Standardized Outbound Resilience (`Microsoft.Extensions.Http.Resilience` / Polly v8):**
   - All outbound HTTP clients (`GotenbergPdfRenderer`, `HttpWebhookDispatcher`) and external SQL executors must configure bounded timeouts, jittered exponential retries (for transient faults only, rewinding seekable spool streams first), circuit breakers, and concurrency bulkheads (`MaxConcurrentRenders`).

## Consequences
- **Positive:** Keeps Handler and Domain method signatures clean (`Task<TemplateDto>`); guarantees 100% uniform RFC 9457 error responses enforced by OpenAPI contract parity tests; isolates external dependency slowdowns.
- **Negative / Trade-offs:** Requires every new domain/application failure scenario to map to a well-defined exception class and `ErrorCode` in `04-error-handling.md`.

## Enforcement
- `NetArchTest` (`CleanArchitectureTests`) forbidding Controllers from returning `ProblemDetails` directly
- `OpenApiContractTests` asserting all `2xx` responses use typed `ApiResponse<T>`/`PagedApiResponse<T>` and all `4xx`/`5xx` responses use RFC 9457 `application/problem+json`
- `SonarAnalyzer.CSharp` (`S2486`) & `BannedSymbols.txt` blocking empty `catch` blocks and secret logging
