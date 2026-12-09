'use client';

import { useQueryClient } from '@tanstack/react-query';
import { SessionProvider, signIn, signOut, useSession } from 'next-auth/react';
import type React from 'react';
import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { ApiError } from '@/lib/api/client';
import type { LoginRequest } from '@/lib/api/types';
import { isSuperAdmin as checkSuperAdmin } from '@/lib/rbac';

const PROACTIVE_REFRESH_BEFORE_MS = 60_000;

interface AuthUser {
  id: string;
  email: string;
  displayName: string;
  systemRole: string;
  tenantId: string | null;
  tenantRole: string | null;
  tenantName: string | null;
}

interface SwitchedTenantResult {
  tenantId: string;
  tenantRole: string;
  tenantName: string;
}

export interface AuthContextValue {
  user: AuthUser | null;
  tenantRole: string | null;
  systemRole: string | null;
  isSuperAdmin: boolean;
  tenantId: string | null;
  tenantName: string | null;
  isAuthenticated: boolean;
  isLoading: boolean;
  sessionExpiring: boolean;
  hasUnsavedChanges: boolean;
  setHasUnsavedChanges: (dirty: boolean) => void;
  login: (req: LoginRequest) => Promise<void>;
  logout: () => Promise<void>;
  extendSession: () => Promise<void>;
  switchTenant: (tenantId: string) => Promise<SwitchedTenantResult>;
  clearActiveTenant: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

function InnerAuthProvider({ children }: { children: React.ReactNode }) {
  const { data: session, status, update } = useSession();
  const queryClient = useQueryClient();
  const [sessionExpiring, setSessionExpiring] = useState(false);
  const [hasUnsavedChanges, setHasUnsavedChanges] = useState(false);
  const refreshTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const clearTimers = useCallback(() => {
    if (refreshTimer.current) clearTimeout(refreshTimer.current);
  }, []);

  const logout = useCallback(async () => {
    clearTimers();
    setSessionExpiring(false);
    setHasUnsavedChanges(false);
    queryClient.clear();
    await fetch('/api/auth/logout', { method: 'POST' }).catch(() => undefined);
    await signOut({ redirect: false });
  }, [clearTimers, queryClient]);

  const extendSession = useCallback(async () => {
    try {
      const refreshRes = await fetch('/api/auth/refresh', { method: 'POST' });
      if (!refreshRes.ok) {
        await logout();
        return;
      }
      await update();
      setSessionExpiring(false);
    } catch {
      setSessionExpiring(true);
    }
  }, [update, logout]);

  useEffect(() => {
    if (session?.error === 'RefreshAccessTokenError') {
      void logout();
    }
  }, [session?.error, logout]);

  // Proactively silent-refresh access token 60s before expiry instead of logging out at 15m.
  useEffect(() => {
    clearTimers();
    const expSec = session?.accessTokenExpiresAt;
    if (!expSec || status !== 'authenticated') return;

    const msLeft = expSec * 1000 - Date.now();
    const delayMs = Math.max(0, msLeft - PROACTIVE_REFRESH_BEFORE_MS);
    refreshTimer.current = setTimeout(() => {
      void extendSession();
    }, delayMs);

    return clearTimers;
  }, [session?.accessTokenExpiresAt, status, clearTimers, extendSession]);

  useEffect(() => {
    const onUnauthorized = () => {
      void logout();
    };
    window.addEventListener('auth:unauthorized', onUnauthorized);
    return () => window.removeEventListener('auth:unauthorized', onUnauthorized);
  }, [logout]);

  const login = useCallback(async (req: LoginRequest) => {
    const res = await signIn('credentials', {
      email: req.email,
      password: req.password,
      redirect: false,
    });
    if (!res || res.error) {
      throw new ApiError(401, 'อีเมลหรือรหัสผ่านไม่ถูกต้อง');
    }
  }, []);

  const switchTenant = useCallback(
    async (nextTenantId: string): Promise<SwitchedTenantResult> => {
      const res = await fetch('/api/auth/active-tenant', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ tenantId: nextTenantId }),
      });

      if (!res.ok) {
        throw new ApiError(res.status, 'ไม่สามารถสลับองค์กร (Tenant) ได้');
      }

      const payload = (await res.json()) as SwitchedTenantResult;
      setHasUnsavedChanges(false);
      await queryClient.cancelQueries({ queryKey: ['tenant'] });
      queryClient.removeQueries({ queryKey: ['tenant'] });
      await update();
      return payload;
    },
    [queryClient, update],
  );

  const clearActiveTenant = useCallback(async () => {
    await fetch('/api/auth/active-tenant', { method: 'DELETE' }).catch(() => undefined);
    setHasUnsavedChanges(false);
    await queryClient.cancelQueries({ queryKey: ['tenant'] });
    queryClient.removeQueries({ queryKey: ['tenant'] });
    await update();
  }, [queryClient, update]);

  const systemRole = session?.user.systemRole ?? null;
  const tenantId = session?.user.tenantId ?? null;
  const tenantRole = session?.user.tenantRole ?? null;
  const tenantName = session?.user.tenantName ?? null;

  const user: AuthUser | null = session?.user
    ? {
        id: session.user.id ?? '',
        email: session.user.email ?? '',
        displayName: session.user.displayName ?? session.user.email ?? '',
        systemRole: systemRole ?? 'User',
        tenantId,
        tenantRole,
        tenantName,
      }
    : null;

  return (
    <AuthContext.Provider
      value={{
        user,
        tenantRole,
        systemRole,
        isSuperAdmin: checkSuperAdmin(systemRole),
        tenantId,
        tenantName,
        isAuthenticated: status === 'authenticated',
        isLoading: status === 'loading',
        sessionExpiring,
        hasUnsavedChanges,
        setHasUnsavedChanges,
        login,
        logout,
        extendSession,
        switchTenant,
        clearActiveTenant,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function AuthProvider({ children }: { children: React.ReactNode }) {
  return (
    <SessionProvider>
      <InnerAuthProvider>{children}</InnerAuthProvider>
    </SessionProvider>
  );
}

export function useAuthContext(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuthContext must be inside <AuthProvider>');
  return ctx;
}
