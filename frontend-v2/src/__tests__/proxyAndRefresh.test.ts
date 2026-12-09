import { NextRequest } from 'next/server';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { sanitizeCallbackUrl } from '@/lib/auth/callbackUrl';
import {
  resetRefreshCoordinator,
  resolveCookieSecure,
  rotateBackendRefreshToken,
} from '@/lib/auth/refreshCoordinator';
import { isAllowedProxyPath, isTenantContextExemptPath } from '@/lib/proxy/proxyHeaders';

function makeFakeJwt(payload: Record<string, unknown>): string {
  const header = Buffer.from(JSON.stringify({ alg: 'HS256', typ: 'JWT' })).toString('base64url');
  const body = Buffer.from(JSON.stringify(payload)).toString('base64url');
  return `${header}.${body}.sig`;
}

describe('BFF Proxy, Single-Flight Refresh & Security Guards', () => {
  beforeEach(() => {
    resetRefreshCoordinator();
  });

  afterEach(() => {
    delete process.env.AUTH_COOKIE_SECURE;
  });

  it('coalesces 5 concurrent refresh calls into exactly 1 backend /api/v1/auth/refresh call (TRAP-05)', async () => {
    const nextJwt = makeFakeJwt({
      sub: 'user-1',
      email: 'author@smk.local',
      name: 'Author One',
      system_role: 'User',
      exp: Math.floor(Date.now() / 1000) + 900,
    });

    const fetchMock = vi.fn(async () => {
      await new Promise((r) => setTimeout(r, 30));
      return new Response(
        JSON.stringify({
          data: {
            accessToken: nextJwt,
            refreshToken: 'rt-rotated-2',
            expiresInSeconds: 900,
            user: {
              id: 'user-1',
              email: 'author@smk.local',
              displayName: 'Author One',
              systemRole: 'User',
              isActive: true,
            },
          },
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      );
    });

    const results = await Promise.all([
      rotateBackendRefreshToken('rt-initial-1', { fetchImpl: fetchMock }),
      rotateBackendRefreshToken('rt-initial-1', { fetchImpl: fetchMock }),
      rotateBackendRefreshToken('rt-initial-1', { fetchImpl: fetchMock }),
      rotateBackendRefreshToken('rt-initial-1', { fetchImpl: fetchMock }),
      rotateBackendRefreshToken('rt-initial-1', { fetchImpl: fetchMock }),
    ]);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    for (const r of results) {
      expect(r.accessToken).toBe(nextJwt);
      expect(r.refreshToken).toBe('rt-rotated-2');
      expect(r.expiresInSeconds).toBe(900);
    }
  });

  it('enforces strict proxy path allowlist and rejects path traversal / arbitrary paths', () => {
    expect(isAllowedProxyPath(['v1', 'templates'])).toBe(true);
    expect(isAllowedProxyPath(['v1', 'templates', 'abc-123:publish'])).toBe(true);
    expect(isAllowedProxyPath(['health', 'ready'])).toBe(true);
    expect(isAllowedProxyPath(['v1', '..', 'internal', 'admin'])).toBe(false);
    expect(isAllowedProxyPath(['v1', '%2e%2e', 'secret'])).toBe(false);
    expect(isAllowedProxyPath(['admin', 'metrics'])).toBe(false);
    expect(isAllowedProxyPath([])).toBe(false);
  });

  it('omits Tenant-Id on Control-Plane, auth, and health routes while keeping Data-Plane routes scoped', () => {
    expect(isTenantContextExemptPath('v1/management/tenants')).toBe(true);
    expect(isTenantContextExemptPath('v1/management/users')).toBe(true);
    expect(isTenantContextExemptPath('v1/auth/me/tenants')).toBe(true);
    expect(isTenantContextExemptPath('health/ready')).toBe(true);
    expect(isTenantContextExemptPath('v1/templates')).toBe(false);
    expect(isTenantContextExemptPath('v1/documents')).toBe(false);
    expect(isTenantContextExemptPath('v1/fonts')).toBe(false);
  });

  it('respects AUTH_COOKIE_SECURE environment policy for local HTTP vs HTTPS', () => {
    process.env.AUTH_COOKIE_SECURE = 'false';
    const httpReq = new NextRequest('http://localhost:3001/api/proxy/v1/templates');
    expect(resolveCookieSecure(httpReq)).toBe(false);

    delete process.env.AUTH_COOKIE_SECURE;
    const httpsReq = new NextRequest('https://portal.sammakorn.co.th/api/proxy/v1/templates');
    expect(resolveCookieSecure(httpsReq)).toBe(true);

    const proxiedHttpsReq = new NextRequest('http://localhost:3001/api/proxy/v1/templates', {
      headers: { 'x-forwarded-proto': 'https' },
    });
    expect(resolveCookieSecure(proxiedHttpsReq)).toBe(true);
  });

  it('blocks Open Redirect callback URLs while permitting safe relative paths', () => {
    expect(sanitizeCallbackUrl('/templates/123?tab=html')).toBe('/templates/123?tab=html');
    expect(sanitizeCallbackUrl('//evil.example.com/phish')).toBe('/');
    expect(sanitizeCallbackUrl('https://evil.example.com')).toBe('/');
    expect(sanitizeCallbackUrl('/\\evil.example.com')).toBe('/');
    expect(sanitizeCallbackUrl('/templates\r\nSet-Cookie: a=b')).toBe('/');
  });
});
