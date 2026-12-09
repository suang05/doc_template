'use client';

import { Loader2 } from 'lucide-react';
import { useRouter, useSearchParams } from 'next/navigation';
import { useEffect } from 'react';
import { useAuthContext } from '@/contexts/AuthContext';
import { sanitizeCallbackUrl } from '@/lib/auth/callbackUrl';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';

export function RoleHomeRedirect() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const { systemRole, tenantRole, tenantId, isAuthenticated, isLoading } = useAuthContext();

  useEffect(() => {
    if (isLoading || !isAuthenticated) return;
    const rawCallback = searchParams.get('callbackUrl');
    const safeCallback = rawCallback ? sanitizeCallbackUrl(rawCallback, '') : '';
    const target =
      safeCallback && safeCallback !== '/'
        ? safeCallback
        : resolveHomeRoute({ systemRole, tenantRole, tenantId });
    router.replace(target);
  }, [isAuthenticated, isLoading, router, searchParams, systemRole, tenantId, tenantRole]);

  return (
    <div className="flex h-full min-h-[240px] items-center justify-center">
      <Loader2 className="w-5 h-5 animate-spin text-primary" />
    </div>
  );
}
