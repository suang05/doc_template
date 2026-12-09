import { type NextRequest, NextResponse } from 'next/server';
import { z } from 'zod';
import type { ApiEnvelope, TenantDto, UserTenantMembershipDto } from '@/lib/api/types';
import {
  ACTIVE_TENANT_COOKIE,
  attachSessionCookie,
  bffProblemJson,
  getBackendInternalUrl,
  readSessionJwt,
  resolveCookieSecure,
} from '@/lib/auth/refreshCoordinator';

const switchTenantSchema = z.object({
  tenantId: z.string().uuid('tenantId must be a valid UUID'),
});

const TENANT_COOKIE_MAX_AGE_SECONDS = 30 * 24 * 60 * 60;

async function resolveTargetTenant(
  accessToken: string,
  systemRole: string,
  tenantId: string,
): Promise<{ tenantId: string; tenantName: string; tenantRole: string } | null> {
  const baseUrl = getBackendInternalUrl();
  const membershipRes = await fetch(`${baseUrl}/api/v1/auth/me/tenants`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    cache: 'no-store',
  }).catch(() => null);

  if (membershipRes?.ok) {
    const json = (await membershipRes.json()) as ApiEnvelope<UserTenantMembershipDto[]>;
    const matched = (json.data ?? []).find((m) => m.tenantId === tenantId);
    if (matched) {
      return {
        tenantId: matched.tenantId,
        tenantName: matched.tenantName,
        tenantRole: matched.tenantRole,
      };
    }
  }

  if (systemRole !== 'SuperAdmin') {
    return null;
  }

  const mgmtRes = await fetch(`${baseUrl}/api/v1/management/tenants/${tenantId}`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    cache: 'no-store',
  }).catch(() => null);

  if (!mgmtRes?.ok) return null;
  const tenantJson = (await mgmtRes.json()) as ApiEnvelope<TenantDto>;
  if (!tenantJson.data) return null;

  return {
    tenantId: tenantJson.data.id,
    tenantName: tenantJson.data.name,
    tenantRole: 'Admin',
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

  const resolved = await resolveTargetTenant(
    sessionJwt.token.backendToken,
    sessionJwt.token.systemRole,
    parsed.data.tenantId,
  );

  if (!resolved) {
    return bffProblemJson(
      403,
      'Forbidden',
      'You do not have access to the requested tenant',
      'TENANT_FORBIDDEN',
    );
  }

  const updatedToken = {
    ...sessionJwt.token,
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
