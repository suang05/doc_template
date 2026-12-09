import type { NextRequest } from 'next/server';
import { ACTIVE_TENANT_COOKIE } from '@/lib/auth/refreshCoordinator';

const ALLOWED_PROXY_PATH_PATTERN = /^(?:v1\/[A-Za-z0-9/_.:-]+|health\/(?:live|ready))$/;

const HOP_BY_HOP_REQUEST_HEADERS = new Set([
  'host',
  'connection',
  'keep-alive',
  'transfer-encoding',
  'te',
  'trailer',
  'upgrade',
  'proxy-authorization',
  'proxy-connection',
  'content-length',
  'cookie',
]);

const HOP_BY_HOP_RESPONSE_HEADERS = new Set([
  'connection',
  'keep-alive',
  'transfer-encoding',
  'te',
  'trailer',
  'upgrade',
  'content-encoding',
]);

export function isAllowedProxyPath(pathSegments: string[]): boolean {
  if (pathSegments.length === 0) return false;
  for (const segment of pathSegments) {
    const trimmed = segment.trim();
    if (!trimmed || trimmed === '.' || trimmed === '..') return false;
    if (trimmed.includes('..') || trimmed.includes('\\') || /%2e/i.test(trimmed)) {
      return false;
    }
  }
  return ALLOWED_PROXY_PATH_PATTERN.test(pathSegments.join('/'));
}

export function isTenantContextExemptPath(normalizedPath: string): boolean {
  return (
    normalizedPath === 'v1/management' ||
    normalizedPath.startsWith('v1/management/') ||
    normalizedPath === 'v1/auth' ||
    normalizedPath.startsWith('v1/auth/') ||
    normalizedPath === 'health' ||
    normalizedPath.startsWith('health/')
  );
}

export function buildUpstreamHeaders(
  req: NextRequest,
  accessToken: string | null | undefined,
  fallbackTenantId: string | null | undefined,
  normalizedPath: string,
): Headers {
  const headers = new Headers();
  req.headers.forEach((value, key) => {
    if (!HOP_BY_HOP_REQUEST_HEADERS.has(key.toLowerCase())) {
      headers.set(key, value);
    }
  });

  headers.delete('x-api-key');
  // Never trust client-supplied Tenant-Id; bind strictly from verified HttpOnly session/cookie.
  headers.delete('Tenant-Id');

  if (accessToken) {
    headers.set('Authorization', `Bearer ${accessToken}`);
  } else {
    headers.delete('authorization');
  }

  if (isTenantContextExemptPath(normalizedPath)) {
    return headers;
  }

  const activeTenantCookie = req.cookies.get(ACTIVE_TENANT_COOKIE)?.value;
  const resolvedTenantId = activeTenantCookie || fallbackTenantId;
  if (resolvedTenantId) {
    headers.set('Tenant-Id', resolvedTenantId);
  }

  return headers;
}

export function copyUpstreamResponseHeaders(upstreamHeaders: Headers): Headers {
  const out = new Headers();
  upstreamHeaders.forEach((value, key) => {
    if (!HOP_BY_HOP_RESPONSE_HEADERS.has(key.toLowerCase())) {
      out.set(key, value);
    }
  });
  return out;
}
