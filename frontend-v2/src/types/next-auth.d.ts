import type { DefaultSession } from 'next-auth';

declare module 'next-auth' {
  interface User {
    displayName: string;
    systemRole: string;
    tenantId: string | null;
    tenantRole: string | null;
    tenantName: string | null;
    backendToken: string;
    backendTokenExp: number;
    refreshToken: string | null;
  }

  interface Session {
    /** Access JWT expiry (Unix seconds) used strictly to schedule proactive silent BFF refresh. */
    accessTokenExpiresAt: number;
    error?: 'RefreshAccessTokenError' | null;
    user: {
      id: string;
      displayName: string;
      systemRole: string;
      tenantId: string | null;
      tenantRole: string | null;
      tenantName: string | null;
    } & DefaultSession['user'];
  }
}

declare module 'next-auth/jwt' {
  interface JWT {
    backendToken: string;
    backendTokenExp: number;
    refreshToken: string | null;
    error?: 'RefreshAccessTokenError' | null;
    displayName: string;
    systemRole: string;
    tenantId: string | null;
    tenantRole: string | null;
    tenantName: string | null;
  }
}
