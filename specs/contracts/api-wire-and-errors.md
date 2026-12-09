# API Wire Contracts, Route Catalog, Auth/RBAC, RFC 9457 Errors & Logging

<scope>
DocumentId: contract-api-wire-and-errors
Role: Authoritative lookup SSoT for the full REST route catalog, auth/token lifecycles, RBAC policies, HTTP headers, 2xx envelopes (with exact JSON field schemas), JSON serialization, Exception-to-HTTP/Worker mapping, RFC 9457 ProblemDetails, semantic log levels, and secret redaction.
</scope>

---

## 1. Planes, Canonical Route Catalog & Query Grammar

- **Prefix & Casing:** `/api/v1/` with plural lowercase `kebab-case` nouns. Exceptions: `/health/live`, `/health/ready`.
- **Control Plane (`/api/v1/management/**`):** `RequireSuperAdmin` only; target `tenantId` in route/command (no ambient `Tenant-Id` header).
- **Data Plane (`/api/v1/**` excl. `/management`, `/auth`, `/health`):** Flat routes (NEVER embed `/tenants/{tenantId}` in URL); tenancy comes exclusively from the `Tenant-Id` header.
- **Google AIP-136 Custom Actions (`POST /api/v1/{resource}/{id:guid}:{verb}`):** `:publish`, `:rollback`, `:deactivate`, `:activate`, `:suspend`, `:cancel`, `:retry`, `:test`, `:commit`.
- **Query Params (`camelCase`):** Offset `?page=1&pageSize=20` (`page >= 1`, `pageSize` 1..100); Cursor `?cursor={opaque}&limit=50` (`limit` 1..100); Sort `?sort=-createdAt,name` (explicit allow-list only).

### 1.1 Canonical Route Catalog (SSoT)
| Plane / Module | Canonical Endpoints |
|---|---|
| **Public & Auth** | `GET /health/live`, `GET /health/ready`, `POST /api/v1/auth/login`, `POST /api/v1/auth/refresh`, `POST /api/v1/auth/logout`, `GET /api/v1/auth/me`, `GET /api/v1/auth/me/tenants` |
| **Control Plane (`Tenancy` / `Identity`)** | `GET/POST /api/v1/management/tenants`, `GET/PUT /api/v1/management/tenants/{id}`, `PUT /api/v1/management/tenants/{id}/quotas`, `POST /api/v1/management/tenants/{id}:suspend`, `:activate`, `GET/POST /api/v1/management/users`, `POST /api/v1/management/users/{id}:deactivate`, `:activate`, `GET /api/v1/management/audit-logs` |
| **Data Plane — `Identity`** | `GET/POST /api/v1/api-keys`, `DELETE /api/v1/api-keys/{id}`, `GET/POST /api/v1/users`, `GET/DELETE /api/v1/users/{id}`, `GET /api/v1/audit-logs` |
| **Data Plane — `Authoring`** | `GET/POST /api/v1/templates`, `GET/PUT/DELETE /api/v1/templates/{id}`, `GET/POST /api/v1/templates/{id}/versions`, `GET /api/v1/templates/{id}/versions/{versionNumber}/source`, `POST /api/v1/templates/{id}:publish`, `:rollback`, `:deactivate`, `POST /api/v1/templates/{id}/validate-payload`, `POST /api/v1/staged-templates`, `GET/DELETE /api/v1/staged-templates/{id}`, `POST /api/v1/staged-templates/{id}:commit`, `GET/POST /api/v1/fonts`, `GET/DELETE /api/v1/fonts/{id}` |
| **Data Plane — `Integration`** | `GET/POST /api/v1/data-connections`, `GET/PUT/DELETE /api/v1/data-connections/{id}`, `POST /api/v1/data-connections/{id}:test`, `GET/POST /api/v1/datasets`, `GET/PUT/DELETE /api/v1/datasets/{id}` |
| **Data Plane — `Rendering`** | `POST /api/v1/documents`, `POST /api/v1/documents/preview`, `GET /api/v1/documents/{id}`, `GET /api/v1/documents/{id}/versions`, `GET /api/v1/documents/{id}/download`, `GET/POST /api/v1/document-jobs`, `GET /api/v1/document-jobs/{id}`, `POST /api/v1/document-jobs/{id}:cancel`, `:retry`, `GET /api/v1/document-jobs/{id}/archive`, `GET /api/v1/logs`, `GET /api/v1/logs/{id}/payload` |

---

## 2. Auth Channels, Token Lifecycles & RBAC Policy Matrix

- **Channel A — M2M API Key:** `Authorization: ApiKey smk_live_{12charPrefix}_{secret}` + `Tenant-Id: {uuid}`. Lookup via `fn_resolve_api_key_by_prefix` (Tier A Redis L2-only cache), verify `HMACSHA256(secret, pepper)` via `CryptographicOperations.FixedTimeEquals`, enforce `key.TenantId == headerTenantId` (`400 TENANT_CONTEXT_MISMATCH`). `ReadOnly` keys permitted ONLY on `GET`, `HEAD`, `/preview`, `/validate*` (`403 INSUFFICIENT_KEY_SCOPE`).
- **Channel B — Portal JWT & Refresh Token Rotation:** `Authorization: Bearer <JWT>` (injected server-side by Next.js BFF from `HttpOnly; SameSite=Lax` cookie, with `Secure` enforced on HTTPS/Production) + `Tenant-Id` on Data Plane.
  - Access JWT TTL: `15 min` (stateless). Refresh Token TTL: `7 days` (256-bit random, SHA-256 hash stored in `refresh_tokens`, rotated on every `POST /api/v1/auth/refresh`). **Reuse Detection:** presenting an already-revoked refresh token immediately revokes the entire `family_id` and returns `401 UNAUTHORIZED`. BFF MUST serialize concurrent refreshes via **Single-Flight Refresh Lock** (`playbooks/06 §2`) so parallel `401` responses never self-trigger reuse revocation.
  - Passwords hashed strictly with **BCrypt work factor `12`**.

| `AuthorizationPolicies` Constant | Plane | Permitted Portal Roles | Permitted M2M Scope | Governed Endpoints |
|---|---|---|---|---|
| `RequireSuperAdmin` | Control | `SystemRole.SuperAdmin` | None | `/api/v1/management/**` |
| `RequireTenantAdmin` | Data | `TenantRole.Admin`, `SuperAdmin` | None | `/api/v1/data-connections/**`, `/api/v1/api-keys/**`, `/api/v1/users/**`, `/api/v1/logs/{id}/payload`, `/api/v1/audit-logs` |
| `CanManageTemplates` | Data | `Admin`, `Author`, `SuperAdmin` | `ReadWrite` | `POST/PUT/DELETE /api/v1/templates/**`, `/api/v1/staged-templates/**`, `/api/v1/fonts/**` |
| `CanManageDatasets` | Data | `Admin`, `Author`, `SuperAdmin` | `ReadWrite` | `/api/v1/datasets/**` |
| `CanGenerateDocuments` | Data | `Admin`, `Author`, `Viewer`, `SuperAdmin` | `ReadWrite` (`ReadOnly` for `GET`, `/preview`, `/validate*`) | `/api/v1/documents/**`, `/api/v1/document-jobs/**`, `GET /api/v1/templates/**`, `GET /api/v1/logs` |

---

## 3. Standardized HTTP Headers

| Header | Dir | Format / Value | Enforcement |
|---|---|---|---|
| `Authorization` | Req | `ApiKey smk_live_...` or `Bearer <jwt>` | Mandatory except `/health/*`, `/api/v1/auth/login`, `/api/v1/auth/refresh`. |
| `Tenant-Id` | Req | Lowercase hyphenated UUIDv7 | Mandatory on 100% of Data Plane (`400 TENANT_CONTEXT_REQUIRED` if missing). |
| `Idempotency-Key` | Req | `1..128` ASCII chars | Mandatory on `POST /api/v1/documents` & `POST /api/v1/document-jobs`. |
| `If-Match` | Req | Quoted `"v{version}"` (e.g. `"v3"`) | Mandatory on collaborative updates (`PUT/PATCH` + `POST /versions`, `:publish`, `:rollback` on `Template`; `PUT` on `Dataset`/`DataConnection`). |
| `ETag` | Res | Quoted `"v{version}"` | Auto-emitted by `ETagResponseFilter` for any DTO implementing `IVersionedDto`. |
| `Location` / `Retry-After` | Res | Relative `/api/v1/...` / Integer seconds | `Location` on `201`/`202`; `Retry-After` on `202` (`2`), `409` in-progress (`2`), `429`. |
| Binary Download Security | Res | `X-Content-SHA256`, `Cache-Control: private, no-store`, `X-Content-Type-Options: nosniff`, RFC 6266 `Content-Disposition` (`filename*=UTF-8''...`) | Mandatory on `/documents/{id}/download`, `/document-jobs/{id}/archive`, `/documents/preview`, `/templates/{id}/versions/{versionNumber}/source`. |

---

## 4. HTTP `2xx` Matrix, Wire Envelopes, JSON & OpenAPI 3.1

| Operation | Status | Application Return | Wire Wrapper | Required Headers |
|---|---|---|---|---|
| Get Single / Update / `:verb` | `200 OK` | `TDto` | `ApiResponse<TDto>` | `ETag: "v{version}"` (if versioned) |
| List Offset | `200 OK` | `PagedResult<TDto>` | `PagedApiResponse<TDto>(Data, PaginationMeta)` | None |
| List Cursor (Logs/Jobs/Audits) | `200 OK` | `CursorPagedResult<TDto>` | `CursorPagedApiResponse<TDto>(Data, CursorPaginationMeta)` | None |
| Sync Create (`templates`, `documents`) | `201 Created` | `TDto` | `ApiResponse<TDto>` | `Location`, `ETag: "v1"` |
| Async Enqueue (`document-jobs`) | `202 Accepted` | `DocumentJobStatusDto` | `ApiResponse<DocumentJobStatusDto>` | `Location`, `Retry-After: 2` |
| Binary Stream / Preview | `200 OK` | `Stream` / `BinaryStreamDto` | Raw `FileStreamResult` (never Base64 JSON) | Binary Download Security headers |
| Delete / Revoke / Logout | `204 No Content` | `Unit` | Empty (0 bytes) | None |

```json
// 1. ApiResponse<T>
{ "data": { "id": "0195f3e0-7c1a-7000-8000-000000000010", "version": 3 } }

// 2. PagedApiResponse<T> (mapped from Application PagedResult<T>)
{
  "data": [ { "id": "0195f3e0-7c1a-7000-8000-000000000010", "slug": "sales-summary" } ],
  "meta": { "page": 1, "pageSize": 20, "totalCount": 142, "totalPages": 8, "hasNextPage": true, "hasPreviousPage": false }
}

// 3. CursorPagedApiResponse<T> (mapped from Application CursorPagedResult<T>)
{
  "data": [ { "id": "0195f3e5-9b00-7000-8000-000000000099", "status": "Succeeded" } ],
  "meta": { "nextCursor": "MjAyNi0xMS0yOFQwMjoxODowMFpfMDE5NWYzZTU=", "limit": 50, "hasMore": true }
}
```
- **`System.Text.Json` Options:** `CamelCase`, `RespectNullableAnnotations = true`, `MaxDepth = 32`, `WhenWritingNull`, `JsonStringEnumConverter` (strings), `JsonNumberHandling.Strict` (reject `NaN`/`Infinity`). Timestamps: ISO-8601 UTC (`DateTimeOffset`). Money/decimals: JSON numbers mapped to `decimal`.
- **OpenAPI 3.1:** Controllers declare only typed `[ProducesResponseType<...>(StatusCodes.Status2xx)]` + `/// <summary>` + `{Module}_{Action}` `operationId`. A single `IOpenApiOperationTransformer` attaches RFC 9457 error responses and required headers globally.

---

## 5. Exception-to-HTTP & Worker Matrix, RFC 9457 & Logging

Single source mapped by `GlobalExceptionHandler` (HTTP) and `DocumentJobWorker` (Queue), consuming canonical `PlatformErrorCodes` (`SmkDoc.Application.Common.Exceptions`) to preserve `Api -> Application` boundary purity without duplicating wire strings. All `4xx`/`5xx` emit bare `application/problem+json` (NEVER wrapped in `ApiResponse<T>`). If `httpContext.Response.HasStarted`, log and call `httpContext.Abort()`.

| Exception / Condition | Origin | Default `errorCode` | HTTP | Worker Retry | Wire `detail` Exposure |
|---|---|---|---|---|---|
| `BadHttpRequestException` / `JsonException` | Api | `MALFORMED_REQUEST` | `400` | Terminal | Safe syntax message |
| Missing / mismatched `Tenant-Id` | Middleware | `TENANT_CONTEXT_REQUIRED` / `TENANT_CONTEXT_MISMATCH` | `400` | Terminal | Explicit header guidance |
| Invalid / expired / reused JWT or ApiKey | Middleware | `UNAUTHORIZED` | `401` | Terminal | Safe auth msg + `WWW-Authenticate` |
| `ForbiddenException` (Role / Scope / Suspended) | Middleware/App | `FORBIDDEN` / `INSUFFICIENT_KEY_SCOPE` / `TENANT_SUSPENDED` | `403` | Terminal | Explicit permission msg |
| `SecurityViolationException` (SSRF / Egress) | Infra | `EGRESS_DENIED` | `403` | Terminal | **Coarsened** (no private IP/DNS) |
| `NotFoundException` (Missing OR Foreign Tenant) | App | `NOT_FOUND` | `404` | Terminal | `"Resource '{id}' was not found."` |
| Unsupported HTTP verb on matched route | Api | `METHOD_NOT_ALLOWED` | `405` | Terminal | Unsupported HTTP method message |
| `ConflictException` / `BusinessRuleViolationException` | Domain/App | `RESOURCE_CONFLICT` / `DUPLICATE_SLUG` / `IDEMPOTENCY_IN_PROGRESS` | `409` | Terminal | Domain invariant msg (`Retry-After: 2` if in-progress) |
| `ConcurrencyVersionMismatchException` / `PreconditionFailedException` | Domain/App/Infra | `PRECONDITION_FAILED` | `412` | Transient | Reload and retry message |
| Body > 5 MB or upload > 20 MB | Kestrel/Api | `PAYLOAD_TOO_LARGE` | `413` | Terminal | Size limit message |
| Unsupported `Content-Type` | Api | `UNSUPPORTED_MEDIA_TYPE` | `415` | Terminal | Allowed MIME types |
| `ValidationException` / `DomainValidationException` | Domain/App | `VALIDATION_FAILED` / `SCHEMA_VALIDATION_FAILED` / `UNSUPPORTED_FORMAT` / `IDEMPOTENCY_KEY_REUSED` | `422` | Terminal | Summary + JSON Pointer `errors[]` |
| `PreconditionRequiredException` (Missing `If-Match`) | Binder | `PRECONDITION_REQUIRED` | `428` | N/A | `If-Match` header required |
| Rate limit permit exhausted | RateLimiter | `RATE_LIMIT_EXCEEDED` | `429` | Transient | Safe msg + `Retry-After` |
| `OperationCanceledException` (`RequestAborted == true` only) | Any | `CLIENT_CLOSED_REQUEST` | `499` | Re-queue | Log at `Debug` only (internal timeouts/cancellations map to `504`/`500`) |
| `TenantContextNotResolvedException` / Unhandled | Any | `INTERNAL_ERROR` | `500` | Transient (<= 3) | **Coarsened:** `"An unexpected error occurred."` |
| `ExternalServiceException` | Infra | `EXTERNAL_SERVICE_UNAVAILABLE` | `503` | Transient (<= 3) | **Coarsened:** service unavailable |
| `TimeoutException` | Infra | `GATEWAY_TIMEOUT` | `504` | Transient (<= 3) | **Coarsened:** upstream timed out |

```json
{
  "type": "https://errors.smkdoc.internal/validation-failed", "title": "Validation Failed", "status": 422,
  "detail": "One or more validation errors occurred.", "instance": "/api/v1/templates",
  "errorCode": "VALIDATION_FAILED", "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "errors": [ { "pointer": "/slug", "code": "INVALID_FORMAT", "detail": "Slug must be lowercase kebab-case." } ]
}
```
- **Semantic Logging (`[LoggerMessage]`):** Built-in `ILogger<T>` + OTel only (ban Serilog/NLog and string interpolation). **Log Once at Boundary.** `LogLevel.Debug` = diagnostics & `499`; `LogLevel.Information` = command/worker milestones; `LogLevel.Warning` = handled `4xx`, retries, rate limits, Redis fallbacks; `LogLevel.Error`/`Critical` = unhandled `5xx`, outages, poison jobs.
  ```csharp
  [LoggerMessage(Level = LogLevel.Warning, Message = "Handled 4xx [{ErrorCode}] (TraceId: {TraceId}): {Message}")]
  private static partial void LogClientError(ILogger logger, string errorCode, string traceId, string message);
  ```
- **Secret Redaction:** Never log raw API keys, peppers, JWTs, refresh tokens, passwords, connection strings, or raw document payloads.
