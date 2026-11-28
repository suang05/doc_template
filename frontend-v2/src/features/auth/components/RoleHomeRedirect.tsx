'use client';

import { useEffect } from 'react';
import { useRouter } from 'next/navigation';
import { useAuthContext } from '@/contexts/AuthContext';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';

export function RoleHomeRedirect() {
  const router = useRouter();
  const { systemRole, role, projectId, isAuthenticated, isLoading } = useAuthContext();

  useEffect(() => {
    if (isLoading || !isAuthenticated) return;
    router.replace(resolveHomeRoute({ systemRole, role, projectId }));
  }, [isAuthenticated, isLoading, projectId, role, router, systemRole]);

  return (
    <div className="flex h-full min-h-[240px] items-center justify-center">
      <div className="w-5 h-5 border-2 border-primary border-t-transparent rounded-full animate-spin" />
    </div>
  );
}
