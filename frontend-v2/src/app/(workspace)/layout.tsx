import { redirect } from 'next/navigation';
import type React from 'react';
import { auth } from '@/auth';
import { ToastProvider } from '@/components/ui/Toast';
import { AuthProvider } from '@/contexts/AuthContext';
import { QueryProvider } from '@/contexts/QueryProvider';
import { AuthGate } from '@/features/auth';

export default async function WorkspaceLayout({ children }: { children: React.ReactNode }) {
  const session = await auth();
  if (!session?.user) {
    redirect('/');
  }
  if (!session.user.tenantId && session.user.systemRole === 'SuperAdmin') {
    redirect('/management/tenants');
  }

  return (
    <QueryProvider>
      <AuthProvider>
        <ToastProvider>
          <AuthGate showSupportBanner>{children}</AuthGate>
        </ToastProvider>
      </AuthProvider>
    </QueryProvider>
  );
}
