import { redirect } from 'next/navigation';
import type React from 'react';
import { auth } from '@/auth';
import { ToastProvider } from '@/components/ui/Toast';
import { AuthProvider } from '@/contexts/AuthContext';
import { QueryProvider } from '@/contexts/QueryProvider';
import { AuthGate } from '@/features/auth';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';

export default async function ManagementLayout({ children }: { children: React.ReactNode }) {
  const session = await auth();
  if (!session?.user) {
    redirect('/');
  }
  if (session.user.systemRole !== 'SuperAdmin') {
    redirect(
      resolveHomeRoute({
        systemRole: session.user.systemRole,
        tenantRole: session.user.tenantRole,
        tenantId: session.user.tenantId,
      }),
    );
  }

  return (
    <QueryProvider>
      <AuthProvider>
        <ToastProvider>
          <AuthGate showSupportBanner={false}>{children}</AuthGate>
        </ToastProvider>
      </AuthProvider>
    </QueryProvider>
  );
}
