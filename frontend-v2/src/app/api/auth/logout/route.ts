import { type NextRequest, NextResponse } from 'next/server';
import {
  clearSessionCookies,
  getBackendInternalUrl,
  readSessionJwt,
} from '@/lib/auth/refreshCoordinator';

export async function POST(req: NextRequest) {
  const sessionJwt = await readSessionJwt(req);
  const refreshToken = sessionJwt?.token?.refreshToken;
  const accessToken = sessionJwt?.token?.backendToken;

  if (refreshToken) {
    await fetch(`${getBackendInternalUrl()}/api/v1/auth/logout`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      },
      body: JSON.stringify({ refreshToken }),
      cache: 'no-store',
    }).catch(() => undefined);
  }

  const response = NextResponse.json({ ok: true });
  clearSessionCookies(response);
  return response;
}
