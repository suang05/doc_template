import { type NextRequest, NextResponse } from 'next/server';
import { z } from 'zod';
import type { ApiEnvelope, TenantDto, UserTenantMembershipDto } from '@/lib/api/types';
import {
  ACTIVE_TENANT_COOKIE,
  applyRotatedTokens,
  attachSessionCookie,
  bffProblemJson,
  clearSessionCookies,
  ensureFreshSessionToken,
  getBackendInternalUrl,
  readSessionJwt,
  resolveCookieSecure,
  rotateBackendRefreshToken,
} from '@/lib/auth/refreshCoordinator';

const switchTenantSchema = z.object({
  tenantId: z.string().uuid('tenantId must be a valid UUID'),
});

const TENANT_COOKIE_MAX_AGE_SECONDS = 30 * 24 * 60 * 60;

interface ResolvedTenantTarget {
  tenantId: string;
  tenantName: string;
  tenantRole: string;
}

type LookupResult =
  | { status: 'ok'; target: ResolvedTenantTarget }
  | { status: 'unauthorized' }
  | { status: 'forbidden' };

async function lookupTargetTenant(
  accessToken: string,
  systemRole: string,
  tenantId: string,
): Promise<LookupResult> {
  const baseUrl = getBackendInternalUrl();
  const membershipRes = await fetch(`${baseUrl}/api/v1/auth/me/tenants`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    cache: 'no-store',
  }).catch(() => null);

  if (membershipRes?.status === 401) {
    return { status: 'unauthorized' };
  }

  if (membershipRes?.ok) {
    const json = (await membershipRes.json()) as ApiEnvelope<UserTenantMembershipDto[]>;
    const matched = (json.data ?? []).find((m) => m.tenantId === tenantId);
    if (matched) {
      return {
        status: 'ok',
        target: {
          tenantId: matched.tenantId,
          tenantName: matched.tenantName,
          tenantRole: matched.tenantRole,
        },
      };
    }
  }

  if (systemRole !== 'SuperAdmin') {
    return { status: 'forbidden' };
  }

  const mgmtRes = await fetch(`${baseUrl}/api/v1/management/tenants/${tenantId}`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    cache: 'no-store',
  }).catch(() => null);

  if (mgmtRes?.status === 401) {
    return { status: 'unauthorized' };
  }
  if (!mgmtRes?.ok) {
    return { status: 'forbidden' };
  }

  const tenantJson = (await mgmtRes.json()) as ApiEnvelope<TenantDto>;
  if (!tenantJson.data) {
    return { status: 'forbidden' };
  }

  return {
    status: 'ok',
    target: { tenantId: tenantJson.data.id, tenantName: tenantJson.data.name, tenantRole: 'Admin' },
  };
}

export async function POST(req: NextRequest) {
  const sessionJwt = await readSessionJwt(req);
  if (!sessionJwt?.token?.backendToken) {
    return bffProblemJson(401, 'Unauthorized', 'Authentication required', 'UNAUTHORIZED');
  }

  const rawBody: unknown = await req.json().catch(() => null);
  const parsed = switchTenantSchema.safeParse(rawBody);
  if (!parsed.success) {
    return bffProblemJson(
      400,
      'Bad Request',
      parsed.error.issues[0]?.message ?? 'Invalid tenantId',
      'VALIDATION_FAILED',
    );
  }

  const proactive = await ensureFreshSessionToken(sessionJwt);
  let activeToken = proactive.token ?? sessionJwt.token;

  let lookup = await lookupTargetTenant(
    activeToken.backendToken,
    activeToken.systemRole,
    parsed.data.tenantId,
  );

  if (lookup.status === 'unauthorized' && activeToken.refreshToken && !proactive.rotatedCookie) {
    try {
      const rotated = await rotateBackendRefreshToken(activeToken.refreshToken);
      activeToken = applyRotatedTokens(activeToken, rotated);
      lookup = await lookupTargetTenant(
        activeToken.backendToken,
        activeToken.systemRole,
        parsed.data.tenantId,
      );
    } catch {
      const expiredRes = bffProblemJson(
        401,
        'Session Expired',
        'Refresh token is expired or revoked',
        'SESSION_EXPIRED',
      );
      clearSessionCookies(expiredRes);
      return expiredRes;
    }
  }

  if (lookup.status === 'unauthorized') {
    const expiredRes = bffProblemJson(
      401,
      'Session Expired',
      'Authentication required',
      'SESSION_EXPIRED',
    );
    clearSessionCookies(expiredRes);
    return expiredRes;
  }

  if (lookup.status !== 'ok') {
    return bffProblemJson(
      403,
      'Forbidden',
      'You do not have access to the requested tenant',
      'TENANT_FORBIDDEN',
    );
  }

  const resolved = lookup.target;
  const updatedToken = {
    ...activeToken,
    tenantId: resolved.tenantId,
    tenantRole: resolved.tenantRole,
    tenantName: resolved.tenantName,
  };

  const secure = resolveCookieSecure(req);
  const response = NextResponse.json({
    ok: true,
    tenantId: resolved.tenantId,
    tenantRole: resolved.tenantRole,
    tenantName: resolved.tenantName,
  });

  response.cookies.set(ACTIVE_TENANT_COOKIE, resolved.tenantId, {
    httpOnly: true,
    sameSite: 'lax',
    path: '/',
    secure,
    maxAge: TENANT_COOKIE_MAX_AGE_SECONDS,
  });

  await attachSessionCookie(response, sessionJwt.cookieName, updatedToken, secure);
  return response;
}

export async function DELETE(req: NextRequest) {
  const sessionJwt = await readSessionJwt(req);
  const response = NextResponse.json({ ok: true });
  response.cookies.delete(ACTIVE_TENANT_COOKIE);

  if (sessionJwt) {
    const clearedToken = {
      ...sessionJwt.token,
      tenantId: null,
      tenantRole: null,
      tenantName: null,
    };
    await attachSessionCookie(
      response,
      sessionJwt.cookieName,
      clearedToken,
      resolveCookieSecure(req),
    );
  }

  return response;
}
