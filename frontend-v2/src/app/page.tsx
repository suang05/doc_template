import { redirect } from 'next/navigation';
import { Suspense } from 'react';
import { auth } from '@/auth';
import { AuthProvider } from '@/contexts/AuthContext';
import { QueryProvider } from '@/contexts/QueryProvider';
import { AuthGate, RoleHomeRedirect } from '@/features/auth';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';

export default async function Home() {
  const session = await auth();
  if (session?.user) {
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
        <Suspense fallback={null}>
          <AuthGate>
            <RoleHomeRedirect />
          </AuthGate>
        </Suspense>
      </AuthProvider>
    </QueryProvider>
  );
}
