# 04 — Error Handling, RFC 9457 ProblemDetails, Structured Logging & Resilience

<context_scope>
DocumentId: 04-error-handling
Role: Authoritative SSoT for the platform error handling policy (Exception vs. Result), the canonical exception-to-HTTP & worker classification matrix, RFC 9457 ProblemDetails wire schema, source-generated structured logging, secret redaction rules, and Polly v8 outbound resilience policies.
PriorityOrder:
  1_UniversalStandard: Exception vs. Result policy, layer-pure exception hierarchy (zero HTTP coupling in Domain/Application), and "Log Once at the Boundary" law.
  2_SystemAndToolingStandard: Canonical Exception-to-HTTP & Worker Classification matrix, RFC 9457 ProblemDetails contract, `[LoggerMessage]` structured logging & secret redaction, and `Microsoft.Extensions.Http.Resilience` (Polly v8) policy matrix.
  3_DomainWorkflowApplication: Anti-enumeration 404 semantics, SSRF/5xx error coarsening, mid-stream abort rule, worker poison-job routing, and AI error-handling guardrails.
DoNotDuplicateHere:
  - MediatR `ValidationBehavior` & `UnitOfWork` catch translation -> see `02-design-patterns.md`
  - OpenTelemetry `ActivitySource` / `Meter` names & Health Check routes -> see `03-system-design.md`
  - Success HTTP `2xx` status codes & `ApiResponse<T>` envelopes -> see `06-conventions.md`
</context_scope>

---

## 1. Error Handling Strategy: Typed Exceptions vs. Result Objects

<error_handling_policy>
CorePolicy:
  SinglePrimaryMechanism: "Use strongly-typed Domain and Application Exceptions for all business rule violations, validation errors, missing resources, concurrency conflicts, and infrastructure failures."
  NoResultMonadWrapper: "Do NOT wrap Handler, Repository, or Domain method return types in generic `Result<T>` or `ErrorOr<T>` monads. Keep method signatures clean (`Task<TemplateDto>`) and let exceptions unwind the stack naturally."
  WhyExceptionsOverResultMonad:
    1_AtomicPipelineAbort: "Throwing an exception automatically aborts `IdempotencyBehavior` (releasing the in-flight lock) and prevents `IUnitOfWork.CommitAsync(ct)` from committing partial state."
    2_SingleTranslationPoint: "Every HTTP failure funnels into `GlobalExceptionHandler` (`IExceptionHandler`), and every async worker failure funnels into the `DocumentJobWorker` catch boundary."
  WhenToUseDiagnosticResultRecords:
    AllowedException: "Use an explicit diagnostic DTO (e.g., `ConnectivityCheckDto(bool IsReachable, int LatencyMs, string? FailureCode)`) ONLY when the business purpose of the endpoint itself is to test an external resource and return a `200 OK` diagnostic report."

LayerExceptionHierarchy:
  DomainLayer (`SmkDoc.Domain/Common/Exceptions/`):
    BaseClass: "`DomainException(string message, string errorCode, Exception? innerException = null)` — must NEVER reference `Microsoft.AspNetCore.Http`."
    Types:
      - "`DomainValidationException`: Invalid Value Object format, empty required argument, or schema mismatch."
      - "`BusinessRuleViolationException`: Illegal aggregate state transition (e.g., publishing an archived template)."
      - "`ConflictException`: Duplicate unique business key (`Slug`, `DocumentRef`) or in-progress idempotency lock."
      - "`ConcurrencyVersionMismatchException`: Phase 1 optimistic concurrency version mismatch (`entity.Version != expectedVersion`)."
  ApplicationLayer (`SmkDoc.Application/Common/Exceptions/`):
    BaseClass: "`AppException(string message, string errorCode, Exception? innerException = null)`"
    Types:
      - "`ValidationException`: Aggregated field-level failures from FluentValidation (`IReadOnlyList<ValidationErrorEntry>`)."
      - "`NotFoundException`: Missing resource OR cross-tenant resource lookup (anti-enumeration defense)."
      - "`PreconditionRequiredException`: Missing `If-Match` header on collaborative update endpoints."
      - "`PreconditionFailedException`: Phase 2 commit-time `DbUpdateConcurrencyException` race."
      - "`ForbiddenException` / `SecurityViolationException`: Insufficient permission, `ReadOnly` API key mutation, or SSRF egress denial (`EGRESS_DENIED`)."
      - "`ExternalServiceException`: Upstream failure or unavailability from Gotenberg, MinIO, or external Tenant DB."
      - "`TenantContextNotResolvedException`: Invariant violation when a Data-Plane handler runs without a resolved `TenantId`."
</error_handling_policy>

---

## 2. Canonical Exception-to-HTTP & Worker Classification Matrix (SSoT)

<exception_to_http_matrix>
# Single authoritative mapping implemented by GlobalExceptionHandler (HTTP) and DocumentJobWorker (Async Queue).

| Exception / Condition | Layer Origin | Default `errorCode` (`UPPER_SNAKE_CASE`) | HTTP Status | Worker Retry Classification | Wire `detail` Exposure Policy |
|---|---|---|---|---|---|
| `BadHttpRequestException` / `JsonException` | Presentation | `MALFORMED_REQUEST` | `400 Bad Request` | **Terminal** (Fail immediately) | Safe syntax error message |
| Missing `Tenant-Id` header on Data Plane | Perimeter Middleware | `TENANT_CONTEXT_REQUIRED` | `400 Bad Request` | **Terminal** | Explicit header guidance |
| `Tenant-Id` header mismatches API Key | Perimeter Middleware | `TENANT_CONTEXT_MISMATCH` | `400 Bad Request` | **Terminal** | Explicit binding mismatch message |
| Missing / invalid / expired JWT or API Key | Perimeter Middleware | `UNAUTHORIZED` | `401 Unauthorized` | **Terminal** | Safe auth message + `WWW-Authenticate: Bearer` |
| `ForbiddenException` (Role / Key Scope / Suspended) | Perimeter / App | `FORBIDDEN` / `INSUFFICIENT_KEY_SCOPE` / `TENANT_SUSPENDED` | `403 Forbidden` | **Terminal** | Explicit permission message |
| `SecurityViolationException` (SSRF / Egress CIDR denied) | Infrastructure | `EGRESS_DENIED` | `403 Forbidden` | **Terminal** | **Coarsened:** Never echo resolved private IP or internal DNS message |
| `NotFoundException` (Missing OR Foreign Tenant ID) | Application | `NOT_FOUND` | `404 Not Found` | **Terminal** | `"Resource '{id}' was not found."` (Anti-Enumeration) |
| `ConflictException` / `BusinessRuleViolationException` | Domain / App | `RESOURCE_CONFLICT` / `DUPLICATE_SLUG` / `IDEMPOTENCY_IN_PROGRESS` | `409 Conflict` | **Terminal** | Domain invariant message (`Retry-After: 2` if in-progress) |
| `ConcurrencyVersionMismatchException` / `PreconditionFailedException` / `DbUpdateConcurrencyException` | Domain / App / Infra | `PRECONDITION_FAILED` | `412 Precondition Failed` | **Transient** (Retry backoff) | `"Resource was modified by another transaction. Reload and retry."` |
| `ValidationException` / `DomainValidationException` | Domain / App | `VALIDATION_FAILED` / `SCHEMA_VALIDATION_FAILED` / `IDEMPOTENCY_KEY_REUSED` | `422 Unprocessable Entity` | **Terminal** | Summary message + JSON Pointer `errors` array |
| `PreconditionRequiredException` (Missing `If-Match`) | Presentation Binder | `PRECONDITION_REQUIRED` | `428 Precondition Required` | N/A (HTTP only) | `"An If-Match header with the current resource version is required."` |
| Rate limit permit exhausted | Rate Limiter | `RATE_LIMIT_EXCEEDED` | `429 Too Many Requests` | **Transient** | Safe limit message + `Retry-After` header |
| `OperationCanceledException` (`RequestAborted` triggered) | Any Layer | `CLIENT_CLOSED_REQUEST` | `499 Client Closed Request` | **Re-queue** (Graceful stop) | No body if response started; logged at `Debug` only |
| `TenantContextNotResolvedException` / Unhandled `Exception` | Any Layer | `INTERNAL_ERROR` | `500 Internal Server Error` | **Transient** (Up to `MaxAttempts = 3`) | **Coarsened:** `"An unexpected error occurred."` (Zero stack trace / SQL leak) |
| `ExternalServiceException` (Gotenberg / MinIO / Tenant DB down) | Infrastructure | `EXTERNAL_SERVICE_UNAVAILABLE` | `503 Service Unavailable` | **Transient** (Up to `MaxAttempts = 3`) | **Coarsened:** `"A required backing service is temporarily unavailable."` |
| `TimeoutException` (Upstream timeout) | Infrastructure | `GATEWAY_TIMEOUT` | `504 Gateway Timeout` | **Transient** (Up to `MaxAttempts = 3`) | **Coarsened:** `"The upstream operation timed out."` |
</exception_to_http_matrix>

---

## 3. RFC 9457 `ProblemDetails` Contract & Boundary Rules

<rfc9457_problem_details_contract>
WireFormatRules:
  ContentType: "`application/problem+json` on 100% of `4xx` and `5xx` responses across Middleware, Rate Limiter, Model Binders, and `GlobalExceptionHandler`."
  MandatoryFields:
    - "`type`: `https://errors.smkdoc.internal/{kebab-case-error-code}`"
    - "`title`: Human-readable category matching Section 2"
    - "`status`: Integer HTTP status code matching response status"
    - "`detail`: Safe/coarsened explanation per Section 2 policy"
    - "`instance`: Request path (`HttpContext.Request.Path`)"
    - "`errorCode`: Stable `UPPER_SNAKE_CASE` identifier"
    - "`traceId`: W3C `Activity.Current?.Id ?? HttpContext.TraceIdentifier`"
    - "`errors`: Present ONLY on `422 Unprocessable Entity` — array of `{ pointer, code, detail }` using RFC 6901 JSON Pointers (`/slug`, `/variables/0/name`)"
  MidStreamResponseHasStartedRule:
    Invariant: "Before writing `ProblemDetails`, `GlobalExceptionHandler` MUST check `if (httpContext.Response.HasStarted)`. If headers/bytes were already flushed (e.g., mid-stream MinIO download failure), log the error and call `httpContext.Abort()` instead of attempting to write JSON into a binary stream."

```json
{
  "type": "https://errors.smkdoc.internal/validation-failed",
  "title": "Validation Failed",
  "status": 422,
  "detail": "One or more validation errors occurred.",
  "instance": "/api/v1/templates",
  "errorCode": "VALIDATION_FAILED",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "errors": [
    {
      "pointer": "/slug",
      "code": "INVALID_FORMAT",
      "detail": "Slug must contain only lowercase alphanumeric characters and hyphens."
    }
  ]
}
```
</rfc9457_problem_details_contract>

---

## 4. Structured Logging (`[LoggerMessage]`) & Secret Redaction Firewall

<structured_logging_standards>
LoggingRules:
  1_BuiltInILoggerWithSourceGen:
    Standard: "Use `.NET 10` built-in `ILogger<T>` with compile-time `[LoggerMessage]` partial methods + OpenTelemetry export. Do NOT introduce third-party logging frameworks (e.g., Serilog/NLog) or string-interpolated `logger.LogInformation($\"...\")` calls."
  2_LogOnceAtTheBoundary:
    Standard: "Handlers, Domain methods, and Repositories must NEVER catch an exception merely to log and rethrow (`catch (Exception ex) { logger.LogError(...); throw; }`). Let exceptions bubble cleanly to `GlobalExceptionHandler` or `DocumentJobWorker`."
  3_SemanticLogLevels:
    - "`LogLevel.Debug`: High-volume diagnostics and `499` client-canceled requests."
    - "`LogLevel.Information`: Business milestone events (`LoggingBehavior` command start/completion, worker job claim/completion)."
    - "`LogLevel.Warning`: Handled `4xx` client/domain errors, rate-limit rejections, transient retry attempts, and Redis fail-open fallbacks."
    - "`LogLevel.Error` / `Critical`: Unhandled `5xx` server errors, infrastructure outages, and exhausted poison-job retries."

```csharp
// Canonical compile-time structured logging signature (Zero boxing / Zero string allocation when disabled)
[LoggerMessage(Level = LogLevel.Warning, Message = "Handled 4xx error [{ErrorCode}] (TraceId: {TraceId}): {Message}")]
private static partial void LogClientError(ILogger logger, string errorCode, string traceId, string message);
```

SecretAndPiiRedactionFirewall:
  StrictlyProhibitedInLogs:
    - "Raw M2M API keys (`smk_live_...`), HMAC peppers, JWTs, or Refresh Tokens (log `KeyPrefix` or `ApiKeyId` only)."
    - "Database connection strings or credentials (`EncryptedConnectionString`, passwords) (log `DataConnectionId` and `Provider` only)."
    - "Raw document input JSON payloads or rendered document contents (log `DocumentId`, `TemplateSlug`, `FileSizeBytes`, and `Sha256Hex` only)."
</structured_logging_standards>

---

## 5. Outbound Dependency Resilience Matrix (Polly v8)

<outbound_resilience_standards>
ResilienceArchitecture:
  LibraryStandard: "Configure `.NET 10` `Microsoft.Extensions.Http.Resilience` (`.AddResilienceHandler(...)` powered by Polly v8) on all outbound typed HTTP clients, and explicit timeouts/row caps on external SQL adapters."
  StreamRewindAndRetrySafetyRule:
    Invariant: "When an outbound request sends a `StreamContent` body (e.g., uploading HTML/assets to Gotenberg or MinIO), the retry callback MUST reset `stream.Position = 0` (from the seekable spool stream) before each retry attempt; otherwise attempt #2 sends an empty 0-byte body."

| Outbound Dependency | Bulkhead (`PermitLimit` / `Queue`) | Per-Attempt / Total Timeout | Retry Policy (Exponential + Jitter) | Circuit Breaker (`50%` Failure Ratio) | Fallback / Failure Translation |
|---|---|---|---|---|---|
| **Gotenberg (`IPdfRenderer`)** | `4` concurrent / `16` queued per pod | `15s` attempt / `30s` total | `2` retries (`500ms` base) on `5xx`, `408`, `HttpRequestException` (rewind stream first) | `30s` window, min `10` reqs -> Break `15s` | Throw `ExternalServiceException` (`503`) |
| **MinIO (`IStoragePort`)** | `16` concurrent / `32` queued per pod | `15s` attempt / `30s` total | `2` retries (`300ms` base) on transient S3/network errors (rewind spool stream first) | `30s` window, min `20` reqs -> Break `15s` | Throw `ExternalServiceException` (`503`) |
| **Outgoing Webhooks (`IWebhookDispatcher`)** | `8` concurrent / `32` queued per pod | `5s` attempt / `10s` total | `2` retries (`1s` base) in-process; if still failing, schedule durable outbox retry (`1m`, `5m`, `30m`) | Per-endpoint host break `60s` after `5` consecutive failures | Persist delivery attempt log; mark webhook event `RetryScheduled` |
| **External Tenant DB (`ITenantSqlExecutor`)** | `8` concurrent queries per tenant | `CommandTimeout = 15s` | `1` retry on transient socket reset only (never retry SQL syntax/timeout errors) | N/A (Enforce `SET TRANSACTION READ ONLY` + `<= 10,000` row cap) | Throw `ExternalServiceException` (`503`) or `DomainValidationException` (`422`) |
| **Redis (`HybridCache` / Rate Limit)** | Multiplexer pool | `500ms` command timeout | `0` application retries (fast fail-open/fail-closed per `03-system-design.md` Section 5) | Handled by `StackExchange.Redis` multiplexer | L2 cache & rate limit fail-open (`Warning` log); revocation cache fail-closed to PostgreSQL |
</outbound_resilience_standards>

---

## 6. AI Error Handling, Logging & Resilience Guardrails

<ai_error_handling_guardrails>
# Explicit guardrails reinforcing Sections 1–5 against common LLM error handling and logging anti-patterns.

Trap1_SwallowingExceptionsOrEmptyCatch:
  Symptom: "Writing `catch (Exception) { }` or `catch { return null; }` inside a Handler, Repository, or Worker."
  WhyBad: "Silently hides production bugs, corrupts business workflows, and masks cancelled `OperationCanceledException` tokens (violates Section 1 `CorePolicy`)."
  Guardrail: "Never write empty catch blocks. Only catch specific anticipated exceptions when performing a defined recovery action (e.g., Redis fail-open fallback or compensating MinIO orphan delete), and always allow `OperationCanceledException` to propagate."

Trap2_LogAndRethrowDuplication:
  Symptom: "Writing `catch (Exception ex) { logger.LogError(ex, \"Failed...\"); throw; }` inside a Command/Query Handler or Repository."
  WhyBad: "Produces duplicate error entries in log aggregators because `GlobalExceptionHandler` already logs the unhandled exception at the boundary (violates Section 4 `2_LogOnceAtTheBoundary`)."
  Guardrail: "Remove try/catch logging blocks from Handlers and Repositories. Let exceptions bubble directly to `GlobalExceptionHandler`."

Trap3_ThrowingExInsteadOfBareThrow:
  Symptom: "Writing `catch (Exception ex) { ...; throw ex; }` instead of `throw;`."
  WhyBad: "Resets the CLR exception stack trace to the catch line, destroying the original line numbers where the failure occurred."
  Guardrail: "Always use bare `throw;` when rethrowing a caught exception, or pass `ex` as `innerException` when wrapping into a domain/application exception."

Trap4_ReturningManualProblemDetailsOrBadRequestFromControllers:
  Symptom: "Writing `return BadRequest(new { error = \"...\" });` or `return NotFound();` inside an API Controller."
  WhyBad: "Bypasses `GlobalExceptionHandler`, omits required RFC 9457 fields (`errorCode`, `traceId`, `type`), and breaks OpenAPI contract parity tests (violates Section 3)."
  Guardrail: "Controllers must never construct error responses. Throw the appropriate typed exception (`DomainValidationException`, `NotFoundException`) in the Domain/Application layer and let `GlobalExceptionHandler` format the RFC 9457 response."

Trap5_LeakingInternalDetailsIn5xxOrSsrfErrors:
  Symptom: "Passing `ex.Message` or `ex.ToString()` into `ProblemDetails.Detail` for `500`, `503`, `504`, or `SecurityViolationException` (`EGRESS_DENIED`)."
  WhyBad: "Leaks internal database table names, Npgsql driver details, stack traces, or internal network IP probing results to external callers (violates Section 2 `Wire detail Exposure Policy`)."
  Guardrail: "Always return the static coarsened detail strings defined in Section 2 for all `5xx` and `SecurityViolationException` responses; record the full exception in server-side structured logs only."

Trap6_LoggingSecretsOrStringInterpolationInLogs:
  Symptom: "Calling `logger.LogInformation($\"Connecting with {connectionString}\")` or passing `apiKey`, `password`, or `token` to a log method."
  WhyBad: "Exposes sensitive credentials in plaintext log storage and allocates unnecessary strings on every call even when the log level is disabled (violates Section 4 `1_BuiltInILoggerWithSourceGen` & `SecretAndPiiRedactionFirewall`)."
  Guardrail: "Use `[LoggerMessage]` partial methods with structured placeholders (`{DataConnectionId}`) and never log secret, token, password, or connection string values."

Trap7_ManualRetryLoopsOrUnrewoundRetryStreams:
  Symptom: "Writing manual `for`/`Thread.Sleep` retry loops, or retrying an HTTP `StreamContent` upload without resetting `stream.Position = 0`."
  WhyBad: "Blocks thread-pool threads synchronously, causes retry storms without jitter, or transmits a 0-byte body on retry attempt #2 (violates Section 5)."
  Guardrail: "Configure declarative Polly v8 pipelines via `.AddResilienceHandler(...)` and always rewind seekable spool streams before retry attempts."

Trap8_RetryingDeterministicWorkerValidationErrors:
  Symptom: "Retrying a `DocumentJob` in the background worker when it throws `DomainValidationException`, `NotFoundException`, or `SecurityViolationException`."
  WhyBad: "Wastes worker capacity on a deterministic failure that will never succeed on retry (violates Section 2 `Worker Retry Classification`)."
  Guardrail: "Classify exceptions using Section 2: transition `Terminal` exceptions immediately to `DocumentJobStatus.Failed` (`Attempts` not retried), and retry only `Transient` exceptions with exponential backoff."
</ai_error_handling_guardrails>
