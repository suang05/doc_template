import { sanitizeCallbackUrl } from '@/lib/auth/callbackUrl';
import {
  ApiError,
  extractErrorMessage,
  getHeaderCaseInsensitive,
  parseErrorResponse,
} from './errorParser';
import type { OpenApiPath, PathQueryParams, ResourceWithETag } from './types';

export { ApiError, extractErrorMessage };

export interface RequestConfig extends RequestInit {
  ifMatch?: string | null;
  idempotencyKey?: string;
  tenantId?: string;
}

export interface BlobDownloadResult {
  blob: Blob;
  fileName: string | null;
  contentType: string;
  contentLength: number | null;
  sha256: string | null;
  etag: string | null;
  headers: Headers;
}

export function formatIfMatch(version: number): string {
  return `"v${version}"`;
}

/**
 * Rewrites backend-relative `/api/v1/*` and `/health/*` paths cleanly to
 * Next.js BFF `/api/proxy/*` endpoints. Direct browser backend URLs are banned.
 */
export function toBffProxyUrl(urlOrPath: string): string {
  const trimmed = urlOrPath.trim();
  if (!trimmed) return '#';

  if (
    trimmed.startsWith('blob:') ||
    trimmed.startsWith('data:') ||
    trimmed.startsWith('/api/proxy/') ||
    trimmed.startsWith('/api/auth/')
  ) {
    return trimmed;
  }

  if (trimmed.startsWith('/api/v1/')) {
    return `/api/proxy${trimmed.slice(4)}`;
  }

  if (trimmed.startsWith('/health/')) {
    return `/api/proxy${trimmed}`;
  }

  return trimmed;
}

/**
 * Type-safe URL builder verified strictly against OpenAPI `paths` and query parameter contracts.
 */
export function buildTypedApiUrl<P extends OpenApiPath>(
  templatePath: P,
  options?: {
    pathParams?: Record<string, string | number>;
    query?: PathQueryParams<P, 'get' & keyof Record<string, unknown>> extends never
      ? never
      : Partial<PathQueryParams<P, 'get' & keyof Record<string, unknown>>>;
  },
): string {
  let resolved: string = templatePath;
  if (options?.pathParams) {
    for (const [key, value] of Object.entries(options.pathParams)) {
      resolved = resolved.replace(`{${key}}`, encodeURIComponent(String(value)));
    }
  }

  const base = toBffProxyUrl(resolved);
  if (!options?.query) return base;

  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(options.query as Record<string, unknown>)) {
    if (value !== undefined && value !== null && value !== '') {
      qs.set(key, String(value));
    }
  }
  const queryStr = qs.toString();
  return queryStr ? `${base}?${queryStr}` : base;
}

function buildPlainHeaders(
  config: RequestConfig,
  defaultJsonContentType: boolean,
): Record<string, string> {
  const headers: Record<string, string> = {};

  if (config.headers) {
    if (config.headers instanceof Headers) {
      config.headers.forEach((value, key) => {
        headers[key] = value;
      });
    } else if (Array.isArray(config.headers)) {
      for (const [key, value] of config.headers) {
        headers[key] = value;
      }
    } else {
      Object.assign(headers, config.headers);
    }
  }

  const hasContentType = Object.keys(headers).some((k) => k.toLowerCase() === 'content-type');
  if (defaultJsonContentType && !hasContentType && !(config.body instanceof FormData)) {
    headers['Content-Type'] = 'application/json';
  }

  if (config.ifMatch?.trim()) {
    headers['If-Match'] = config.ifMatch.trim();
  }
  if (config.idempotencyKey?.trim()) {
    headers['Idempotency-Key'] = config.idempotencyKey.trim();
  }
  if (config.tenantId?.trim()) {
    headers['Tenant-Id'] = config.tenantId.trim();
  }

  return headers;
}

function handleUnauthorizedSession(endpoint: string, status: number): void {
  if (
    status === 401 &&
    typeof window !== 'undefined' &&
    !endpoint.includes('/auth/login') &&
    !endpoint.includes('/auth/refresh') &&
    window.location.pathname !== '/'
  ) {
    const safeCallback = sanitizeCallbackUrl(window.location.pathname + window.location.search);
    const redirectTarget = `/?expired=true&callbackUrl=${encodeURIComponent(safeCallback)}`;
    window.location.assign(redirectTarget);
  }
}

function parseContentDispositionFilename(disposition: string | null): string | null {
  if (!disposition) return null;
  const utfMatch = disposition.match(/filename\*\s*=\s*UTF-8''([^;\n]+)/i);
  if (utfMatch?.[1]) {
    try {
      return decodeURIComponent(utfMatch[1].replace(/['"]/g, '').trim());
    } catch {
      return utfMatch[1].replace(/['"]/g, '').trim();
    }
  }
  const plainMatch = disposition.match(/filename[^;=\n]*=\s*((['"]).*?\2|[^;\n]*)/i);
  return plainMatch?.[1] ? plainMatch[1].replace(/['"]/g, '').trim() : null;
}

function toFetchInit(config: RequestConfig, headers: Record<string, string>): RequestInit {
  const {
    ifMatch: _ifMatch,
    idempotencyKey: _idemp,
    tenantId: _tid,
    headers: _h,
    ...rest
  } = config;
  return { ...rest, headers };
}

async function executeRequest(
  endpoint: string,
  config: RequestConfig = {},
  defaultJsonContentType = true,
): Promise<Response> {
  const url = toBffProxyUrl(endpoint);
  const headers = buildPlainHeaders(config, defaultJsonContentType);
  const response = await fetch(url, toFetchInit(config, headers));

  if (!response.ok) {
    handleUnauthorizedSession(endpoint, response.status);
    throw await parseErrorResponse(response);
  }

  return response;
}

function extractDownloadMetadata(headers: Headers) {
  const disposition = getHeaderCaseInsensitive(headers, 'content-disposition');
  return {
    fileName: parseContentDispositionFilename(disposition),
    contentType: getHeaderCaseInsensitive(headers, 'content-type') || 'application/octet-stream',
    sha256: getHeaderCaseInsensitive(headers, 'X-Content-SHA256'),
    etag: getHeaderCaseInsensitive(headers, 'ETag'),
  };
}

export async function apiRequestWithMeta<T>(
  endpoint: string,
  config: RequestConfig = {},
): Promise<ResourceWithETag<T>> {
  const response = await executeRequest(endpoint, config, true);
  const etag = getHeaderCaseInsensitive(response.headers, 'ETag');

  if (response.status === 204 || response.status === 205) {
    return { data: undefined as T, etag, headers: response.headers };
  }

  const contentType = getHeaderCaseInsensitive(response.headers, 'content-type') || '';
  if (contentType && !contentType.includes('application/json') && !contentType.includes('+json')) {
    return { data: undefined as T, etag, headers: response.headers };
  }

  const data = (await response.json()) as T;
  return { data, etag, headers: response.headers };
}

export async function apiClient<T>(endpoint: string, config: RequestConfig = {}): Promise<T> {
  const result = await apiRequestWithMeta<T>(endpoint, config);
  return result.data;
}

export async function apiClientText(endpoint: string, config: RequestConfig = {}): Promise<string> {
  const response = await executeRequest(endpoint, config, false);
  return response.text();
}

export async function apiClientBlob(
  endpoint: string,
  config: RequestConfig = {},
): Promise<BlobDownloadResult> {
  const response = await executeRequest(endpoint, config, true);
  const { fileName, contentType, sha256, etag } = extractDownloadMetadata(response.headers);
  const lengthStr = getHeaderCaseInsensitive(response.headers, 'content-length');
  const parsedLen = lengthStr ? Number.parseInt(lengthStr, 10) : Number.NaN;
  const contentLength = Number.isFinite(parsedLen) ? parsedLen : null;

  const blob = await response.blob();
  return { blob, fileName, contentType, contentLength, sha256, etag, headers: response.headers };
}
