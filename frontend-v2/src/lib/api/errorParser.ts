import {
  mapPointerErrors,
  type ProblemDetailsErrorItem,
  type ProblemDetailsPayload,
  parseRetryAfterSeconds,
  problemDetailsSchema,
} from './problemDetails';

export interface ErrorRateLimitMeta {
  retryAfterSeconds?: number;
  rateLimitRemaining?: number;
  rateLimitResetSeconds?: number;
}

export class ApiError extends Error {
  status: number;
  problemDetails?: ProblemDetailsPayload;
  errorCode?: string;
  traceId?: string;
  detail?: string;
  fieldErrors: Record<string, string>;
  rawErrors: ProblemDetailsErrorItem[];
  retryAfterSeconds?: number;
  rateLimitRemaining?: number;
  rateLimitResetSeconds?: number;

  constructor(
    status: number,
    message: string,
    problemDetails?: ProblemDetailsPayload,
    meta?: ErrorRateLimitMeta,
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.problemDetails = problemDetails;
    this.errorCode = problemDetails?.errorCode;
    this.traceId = problemDetails?.traceId;
    this.detail = problemDetails?.detail;
    this.rawErrors = problemDetails?.errors ?? [];
    this.fieldErrors = mapPointerErrors(problemDetails?.errors);
    this.retryAfterSeconds = meta?.retryAfterSeconds;
    this.rateLimitRemaining = meta?.rateLimitRemaining;
    this.rateLimitResetSeconds = meta?.rateLimitResetSeconds;
  }
}

export function extractErrorMessage(err: unknown, fallback = 'เกิดข้อผิดพลาดในการเชื่อมต่อระบบ'): string {
  if (err instanceof ApiError) {
    return err.detail || err.message || fallback;
  }
  if (err instanceof Error && err.message.trim().length > 0) {
    return err.message;
  }
  if (typeof err === 'string' && err.trim().length > 0) {
    return err;
  }
  return fallback;
}

export function getHeaderCaseInsensitive(
  headers: Headers | undefined,
  name: string,
): string | null {
  if (!headers || typeof headers.get !== 'function') return null;
  return headers.get(name) ?? headers.get(name.toLowerCase());
}

function parseOptionalInt(value: string | null): number | undefined {
  if (!value) return undefined;
  const parsed = Number.parseInt(value.trim(), 10);
  return Number.isFinite(parsed) && parsed >= 0 ? parsed : undefined;
}

function extractFallbackMessage(raw: unknown): string | undefined {
  if (!raw || typeof raw !== 'object') return undefined;
  const record = raw as Record<string, unknown>;
  for (const field of ['detail', 'message', 'title', 'error'] as const) {
    const val = record[field];
    if (typeof val === 'string' && val.length > 0) {
      return val;
    }
  }
  return undefined;
}

export async function parseErrorResponse(response: Response): Promise<ApiError> {
  const defaultMessage = `HTTP Error ${response.status}: ${response.statusText || 'Request failed'}`;
  const meta: ErrorRateLimitMeta = {
    retryAfterSeconds: parseRetryAfterSeconds(
      getHeaderCaseInsensitive(response.headers, 'Retry-After'),
    ),
    rateLimitRemaining: parseOptionalInt(
      getHeaderCaseInsensitive(response.headers, 'RateLimit-Remaining') ??
        getHeaderCaseInsensitive(response.headers, 'X-RateLimit-Remaining'),
    ),
    rateLimitResetSeconds: parseOptionalInt(
      getHeaderCaseInsensitive(response.headers, 'RateLimit-Reset') ??
        getHeaderCaseInsensitive(response.headers, 'X-RateLimit-Reset'),
    ),
  };

  let problemDetails: ProblemDetailsPayload | undefined;
  let message = defaultMessage;

  try {
    const raw: unknown = await response.json();
    const parsed = problemDetailsSchema.safeParse(raw);
    if (parsed.success) {
      problemDetails = parsed.data;
    }
    const resolvedMessage = extractFallbackMessage(raw);
    if (resolvedMessage) {
      message = resolvedMessage;
    }
  } catch {
    // Non-JSON response; retain HTTP status message.
  }

  return new ApiError(response.status, message, problemDetails, meta);
}
