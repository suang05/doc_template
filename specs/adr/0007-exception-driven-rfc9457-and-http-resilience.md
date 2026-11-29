# ADR-0007: Exception-Driven RFC 9457 ProblemDetails & Standardized Outbound Resilience

## Status
Accepted (Amended)

## Context
Mixing `Result<T>` monads with exceptions fragments control flow and bypasses pipeline aborts. Outbound HTTP/SQL calls to Gotenberg, MinIO, tenant databases, and customer webhooks require uniform timeout, retry, bulkhead, circuit-breaker, and SSRF IP-pinning controls.

## Decision
1. **Single Exception-Driven Error Strategy (No `Result<T>` Wrapper):**
   - Domain and Application throw typed exceptions (`DomainException`, `AppException`) carrying a stable `UPPER_SNAKE_CASE` `ErrorCode` with zero HTTP status coupling.
   - `GlobalExceptionHandler` (`IExceptionHandler` in `SmkDoc.Api`) is the sole translator to **RFC 9457 `application/problem+json`** (`type`, `title`, `status`, `detail`, `instance`, `errorCode`, `traceId`, and `422` RFC 6901 JSON Pointer `errors[]`), checking `Response.HasStarted` -> `httpContext.Abort()` for mid-stream faults.
   - Handlers/Repositories never catch exceptions merely to log-and-rethrow; Controllers never return manual `ProblemDetails`.
2. **Source-Generated Structured Logging (`[LoggerMessage]`):**
   - Use compile-time `[LoggerMessage]` partial methods on built-in `ILogger<T>` exported via OpenTelemetry. Ban Serilog/NLog and raw secret/PII logging.
3. **Standardized Outbound Resilience (`Microsoft.Extensions.Http.Resilience` / Polly v8):**
   - Configure bounded bulkheads, timeouts, jittered retries (rewinding seekable `HybridSpoolStream.Position = 0` before retry), and circuit breakers on all outbound clients.
   - Outgoing webhooks pin validated IPs via `SocketsHttpHandler.ConnectCallback` with `AllowAutoRedirect = false`.

## Consequences
- **Positive:** Clean Handler signatures (`Task<TDto>`); 100% uniform RFC 9457 error contracts; resilient, SSRF-hardened outbound calls.
- **Negative / Trade-offs:** Every failure scenario must map cleanly in `specs/contracts/api-wire-and-errors.md`.

## Enforcement
- `ArchitectureFirewallTests` banning manual `ProblemDetails` in Controllers; `OpenApiContractTests`; `SonarAnalyzer` (`S2486`), Semgrep (`no-empty-catch`, `no-log-and-rethrow`, `no-secret-logging`), and `BannedSymbols.txt`.
