import NextAuth, { type Session } from 'next-auth';
import type { JWT } from 'next-auth/jwt';
import Credentials from 'next-auth/providers/credentials';
import type { ApiEnvelope, AuthTokensDto, UserTenantMembershipDto } from '@/lib/api/types';
import { decodeBackendJwt, shouldRefreshBackendToken } from '@/lib/auth/jwt';
import {
  applyRotatedTokens,
  getBackendInternalUrl,
  rotateBackendRefreshToken,
} from '@/lib/auth/refreshCoordinator';

const SESSION_MAX_AGE_SECONDS = 7 * 24 * 60 * 60;

async function loginAgainstBackend(email: string, password: string): Promise<AuthTokensDto | null> {
  const res = await fetch(`${getBackendInternalUrl()}/api/v1/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
    cache: 'no-store',
  }).catch(() => null);

  if (!res?.ok) return null;

  const json = (await res.json()) as ApiEnvelope<AuthTokensDto | null>;
  return json.data?.accessToken ? json.data : null;
}

async function fetchInitialTenantMembership(
  accessToken: string,
): Promise<UserTenantMembershipDto | null> {
  const res = await fetch(`${getBackendInternalUrl()}/api/v1/auth/me/tenants`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    cache: 'no-store',
  }).catch(() => null);

  if (!res?.ok) return null;
  const json = (await res.json()) as ApiEnvelope<UserTenantMembershipDto[]>;
  const active = (json.data ?? []).find((m) => m.tenantStatus === 'Active');
  return active ?? json.data?.[0] ?? null;
}

async function refreshBackendToken(token: JWT): Promise<JWT> {
  if (!token.refreshToken) {
    return { ...token, error: 'RefreshAccessTokenError' };
  }
  try {
    const rotated = await rotateBackendRefreshToken(token.refreshToken);
    return applyRotatedTokens(token, rotated);
  } catch {
    return { ...token, error: 'RefreshAccessTokenError' };
  }
}

const nextAuth = NextAuth({
  session: { strategy: 'jwt', maxAge: SESSION_MAX_AGE_SECONDS },
  pages: { signIn: '/' },
  providers: [
    Credentials({
      credentials: {
        email: { label: 'Email', type: 'email' },
        password: { label: 'Password', type: 'password' },
      },
      authorize: async (credentials) => {
        const email = credentials?.email;
        const password = credentials?.password;
        if (typeof email !== 'string' || typeof password !== 'string') return null;

        const loginData = await loginAgainstBackend(email, password);
        if (!loginData) return null;

        const payload = decodeBackendJwt(loginData.accessToken);
        if (!payload) return null;

        const systemRole = loginData.user?.systemRole ?? payload.system_role ?? 'User';
        const initialMembership =
          systemRole === 'SuperAdmin'
            ? null
            : await fetchInitialTenantMembership(loginData.accessToken);

        return {
          id: loginData.user?.id ?? payload.sub,
          email: loginData.user?.email ?? payload.email,
          displayName: loginData.user?.displayName ?? payload.name ?? email,
          systemRole,
          tenantId: initialMembership?.tenantId ?? null,
          tenantRole: initialMembership?.tenantRole ?? null,
          tenantName: initialMembership?.tenantName ?? null,
          backendToken: loginData.accessToken,
          backendTokenExp:
            payload.exp ?? Math.floor(Date.now() / 1000) + (loginData.expiresInSeconds || 900),
          refreshToken: loginData.refreshToken ?? null,
        };
      },
    }),
  ],
  callbacks: {
    async jwt({ token, user }): Promise<JWT> {
      if (user) {
        token.backendToken = user.backendToken;
        token.backendTokenExp = user.backendTokenExp;
        token.refreshToken = user.refreshToken;
        token.displayName = user.displayName;
        token.systemRole = user.systemRole;
        token.tenantId = user.tenantId;
        token.tenantRole = user.tenantRole;
        token.tenantName = user.tenantName;
        token.error = null;
        return token;
      }

      if (shouldRefreshBackendToken(token.backendTokenExp) && token.refreshToken) {
        return await refreshBackendToken(token);
      }

      return token;
    },
    session({ session, token }: { session: Session; token: JWT }): Session {
      // Never expose raw backendToken or refreshToken to browser client session payload.
      session.accessTokenExpiresAt = token.backendTokenExp;
      session.error = token.error ?? null;
      session.user.id = token.sub ?? '';
      session.user.email = token.email ?? '';
      session.user.displayName = token.displayName;
      session.user.systemRole = token.systemRole;
      session.user.tenantId = token.tenantId;
      session.user.tenantRole = token.tenantRole;
      session.user.tenantName = token.tenantName;
      return session;
    },
  },
});

export const { handlers, auth, signIn, signOut } = nextAuth;
export const { GET, POST } = handlers;
