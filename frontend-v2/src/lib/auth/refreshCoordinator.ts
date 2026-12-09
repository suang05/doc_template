import { type NextRequest, NextResponse } from 'next/server';
import { encode, getToken, type JWT } from 'next-auth/jwt';
import type { ApiEnvelope, AuthTokensDto } from '@/lib/api/types';
import { decodeBackendJwt, shouldRefreshBackendToken } from './jwt';
import { InMemoryRefreshLock, type IRefreshLock } from './refreshLock';

export const ACTIVE_TENANT_COOKIE = 'smk_active_tenant_id';
const STANDARD_SESSION_COOKIE = 'authjs.session-token';
const SECURE_SESSION_COOKIE = '__Secure-authjs.session-token';
const SESSION_MAX_AGE_SECONDS = 7 * 24 * 60 * 60;
const DEFAULT_REPLAY_GRACE_MS = 3000;

export function getBackendInternalUrl(): string {
  return process.env.API_INTERNAL_URL || 'http://localhost:8080';
}

export interface RotatedBackendTokens {
  accessToken: string;
  refreshToken: string;
  expiresInSeconds: number;
  exp: number;
  displayName: string;
  systemRole: string;
}

interface RefreshCoordinatorOptions {
  fetchImpl?: typeof fetch;
  replayGraceMs?: number;
}

const GLOBAL_LOCK_SYMBOL = Symbol.for('smk.doc.auth.refreshLock');

function getRefreshLock(): IRefreshLock<RotatedBackendTokens> {
  const g = globalThis as Record<symbol, IRefreshLock<RotatedBackendTokens> | undefined>;
  if (!g[GLOBAL_LOCK_SYMBOL]) {
    g[GLOBAL_LOCK_SYMBOL] = new InMemoryRefreshLock<RotatedBackendTokens>();
  }
  return g[GLOBAL_LOCK_SYMBOL];
}

export function resetRefreshCoordinator(): void {
  getRefreshLock().clear();
}

function getAuthSecret(): string {
  return process.env.AUTH_SECRET || process.env.NEXTAUTH_SECRET || '';
}

export function resolveCookieSecure(req: NextRequest): boolean {
  if (process.env.AUTH_COOKIE_SECURE === 'false') {
    return false;
  }
  const forwardedProto = req.headers.get('x-forwarded-proto')?.split(',')[0]?.trim().toLowerCase();
  const isHttps = req.nextUrl.protocol === 'https:' || forwardedProto === 'https';
  return process.env.NODE_ENV === 'production' || isHttps;
}

/**
 * Coordinates single-flight refresh token rotation per incoming refresh token.
 * Concurrent 401 requests coalesce into one backend POST /api/v1/auth/refresh call,
 * preventing false family revocation under token rotation.
 */
export async function rotateBackendRefreshToken(
  refreshToken: string,
  options: RefreshCoordinatorOptions = {},
): Promise<RotatedBackendTokens> {
  const trimmedToken = refreshToken.trim();
  if (!trimmedToken) {
    throw new Error('Refresh token is missing');
  }

  const graceMs = options.replayGraceMs ?? DEFAULT_REPLAY_GRACE_MS;
  const fetchImpl = options.fetchImpl ?? fetch;

  return getRefreshLock().execute(trimmedToken, graceMs, async () => {
    const response = await fetchImpl(`${getBackendInternalUrl()}/api/v1/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: trimmedToken }),
      cache: 'no-store',
    });

    if (!response.ok) {
      throw new Error(`Refresh failed with HTTP ${response.status}`);
    }

    const json = (await response.json()) as ApiEnvelope<AuthTokensDto>;
    const payload = json.data;
    if (!payload?.accessToken) {
      throw new Error('Refresh response missing accessToken');
    }

    const decoded = decodeBackendJwt(payload.accessToken);
    const expiresInSeconds = payload.expiresInSeconds || 900;
    const exp = decoded?.exp ?? Math.floor(Date.now() / 1000) + expiresInSeconds;

    return {
      accessToken: payload.accessToken,
      refreshToken: payload.refreshToken || trimmedToken,
      expiresInSeconds,
      exp,
      displayName: payload.user?.displayName ?? decoded?.name ?? '',
      systemRole: payload.user?.systemRole ?? decoded?.system_role ?? 'User',
    };
  });
}

export interface ResolvedSessionJwt {
  token: JWT;
  cookieName: string;
}

export function applyRotatedTokens(token: JWT, rotated: RotatedBackendTokens): JWT {
  return {
    ...token,
    backendToken: rotated.accessToken,
    refreshToken: rotated.refreshToken,
    backendTokenExp: rotated.exp,
    displayName: rotated.displayName || token.displayName,
    systemRole: rotated.systemRole || token.systemRole,
    error: null,
  };
}

export interface FreshSessionOutcome {
  token: JWT | null;
  rotatedCookie: { cookieName: string; token: JWT } | null;
  failed: boolean;
}

/**
 * Shared proactive refresh helper (< 60s remaining) used by both BFF proxy and
 * `/api/auth/active-tenant` so near-expiry tokens never fail spuriously.
 */
export async function ensureFreshSessionToken(
  sessionJwt: ResolvedSessionJwt | null,
): Promise<FreshSessionOutcome> {
  const token = sessionJwt?.token ?? null;
  const needsRefresh =
    sessionJwt &&
    token?.refreshToken &&
    typeof token.backendTokenExp === 'number' &&
    shouldRefreshBackendToken(token.backendTokenExp);

  if (!needsRefresh || !token?.refreshToken) {
    return { token, rotatedCookie: null, failed: false };
  }

  try {
    const rotated = await rotateBackendRefreshToken(token.refreshToken);
    const updated = applyRotatedTokens(token, rotated);
    return {
      token: updated,
      rotatedCookie: { cookieName: sessionJwt.cookieName, token: updated },
      failed: false,
    };
  } catch {
    return { token, rotatedCookie: null, failed: true };
  }
}

export function bffProblemJson(
  status: number,
  title: string,
  detail: string,
  errorCode = 'BFF_ERROR',
): NextResponse {
  return NextResponse.json(
    {
      type: `https://docs.smk-doc.local/errors/${errorCode.toLowerCase()}`,
      title,
      status,
      detail,
      errorCode,
    },
    {
      status,
      headers: { 'Content-Type': 'application/problem+json' },
    },
  );
}

export async function readSessionJwt(req: NextRequest): Promise<ResolvedSessionJwt | null> {
  const secret = getAuthSecret();
  if (!secret) return null;

  const candidates = req.cookies.has(SECURE_SESSION_COOKIE)
    ? [SECURE_SESSION_COOKIE, STANDARD_SESSION_COOKIE]
    : [STANDARD_SESSION_COOKIE, SECURE_SESSION_COOKIE];

  for (const cookieName of candidates) {
    if (!req.cookies.has(cookieName)) continue;
    const token = await getToken({
      req,
      secret,
      cookieName,
      salt: cookieName,
    });
    if (token) {
      return { token, cookieName };
    }
  }

  return null;
}

export async function attachSessionCookie(
  response: NextResponse,
  cookieName: string,
  updatedToken: JWT,
  secure?: boolean,
): Promise<boolean> {
  const secret = getAuthSecret();
  if (!secret) return false;

  const encoded = await encode({
    token: updatedToken,
    secret,
    salt: cookieName,
    maxAge: SESSION_MAX_AGE_SECONDS,
  });

  const isSecure = secure ?? cookieName.startsWith('__Secure-');
  response.cookies.set(cookieName, encoded, {
    httpOnly: true,
    sameSite: 'lax',
    path: '/',
    secure: isSecure,
    maxAge: SESSION_MAX_AGE_SECONDS,
  });
  return true;
}

export function clearSessionCookies(response: NextResponse): void {
  response.cookies.delete(STANDARD_SESSION_COOKIE);
  response.cookies.delete(SECURE_SESSION_COOKIE);
  response.cookies.delete(ACTIVE_TENANT_COOKIE);
}
