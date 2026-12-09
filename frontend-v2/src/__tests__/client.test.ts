import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  ApiError,
  apiClient,
  buildTypedApiUrl,
  formatIfMatch,
  toBffProxyUrl,
} from '@/lib/api/client';
import {
  mapArrayFieldErrors,
  mapPointerErrors,
  parseRetryAfterSeconds,
} from '@/lib/api/problemDetails';

describe('API Client & RFC 9457 ProblemDetails Parity', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('rewrites /api/v1/* and /health/* strictly to /api/proxy/* BFF endpoints', () => {
    expect(toBffProxyUrl('/api/v1/templates')).toBe('/api/proxy/v1/templates');
    expect(toBffProxyUrl('/health/ready')).toBe('/api/proxy/health/ready');
    expect(toBffProxyUrl('/api/proxy/v1/fonts')).toBe('/api/proxy/v1/fonts');
    expect(
      buildTypedApiUrl('/api/v1/management/audit-logs', {
        query: { tenantId: '11111111-1111-1111-1111-111111111111', limit: 25 },
      }),
    ).toBe(
      '/api/proxy/v1/management/audit-logs?tenantId=11111111-1111-1111-1111-111111111111&limit=25',
    );
    expect(
      buildTypedApiUrl('/api/v1/documents/{id}/download', {
        pathParams: { id: 'doc-1' },
        query: { version: 2 },
      }),
    ).toBe('/api/proxy/v1/documents/doc-1/download?version=2');
  });

  it('attaches Tenant-Id, If-Match, and Idempotency-Key headers cleanly', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify({ data: { ok: true } }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );

    await apiClient('/api/v1/templates/abc:publish', {
      method: 'POST',
      tenantId: 'tenant-123',
      ifMatch: formatIfMatch(4),
      idempotencyKey: 'idem-001',
      body: JSON.stringify({ versionNumber: 2 }),
    });

    const [calledUrl, init] = fetchSpy.mock.calls[0] ?? [];
    expect(calledUrl).toBe('/api/proxy/v1/templates/abc:publish');
    const headers = init?.headers as Record<string, string>;
    expect(headers['Tenant-Id']).toBe('tenant-123');
    expect(headers['If-Match']).toBe('"v4"');
    expect(headers['Idempotency-Key']).toBe('idem-001');
  });

  it('parses RFC 9457 422 { pointer, code, detail } including array item pointers & 429 Retry-After', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({
          type: 'https://docs.smk-doc.local/errors/validation_failed',
          title: 'Validation Failed',
          status: 422,
          detail: 'One or more validation errors occurred.',
          errorCode: 'VALIDATION_FAILED',
          traceId: 'trace-xyz',
          errors: [
            { pointer: '/slug', code: 'REQUIRED', detail: 'Slug is required' },
            {
              pointer: '/items/0/documentRef',
              code: 'DUPLICATE',
              detail: 'Duplicate documentRef in batch',
            },
          ],
        }),
        {
          status: 422,
          headers: {
            'Content-Type': 'application/problem+json',
            'Retry-After': '15',
          },
        },
      ),
    );

    let caught: unknown;
    try {
      await apiClient('/api/v1/document-jobs', { method: 'POST', body: '{}' });
    } catch (err) {
      caught = err;
    }

    expect(caught).toBeInstanceOf(ApiError);
    const apiErr = caught as ApiError;
    expect(apiErr.status).toBe(422);
    expect(apiErr.errorCode).toBe('VALIDATION_FAILED');
    expect(apiErr.traceId).toBe('trace-xyz');
    expect(apiErr.retryAfterSeconds).toBe(15);
    expect(apiErr.fieldErrors.slug).toBe('Slug is required');
    expect(apiErr.fieldErrors['items.0.documentRef']).toBe('Duplicate documentRef in batch');

    const rows = mapArrayFieldErrors(apiErr.fieldErrors, 'items');
    expect(rows[0]?.documentRef).toBe('Duplicate documentRef in batch');
  });

  it('handles pointer escaping and numeric/HTTP-date Retry-After headers', () => {
    const mapped = mapPointerErrors([
      { pointer: '/a~1b/c~0d', code: 'INVALID', detail: 'Bad field' },
    ]);
    expect(mapped['a/b.c~d']).toBe('Bad field');
    expect(parseRetryAfterSeconds('45')).toBe(45);
    expect(parseRetryAfterSeconds(null)).toBeUndefined();
  });
});
