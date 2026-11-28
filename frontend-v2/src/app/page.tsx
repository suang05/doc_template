import { redirect } from 'next/navigation';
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
        role: session.user.role,
        projectId: session.user.projectId,
      }),
    );
  }

  return (
    <QueryProvider>
      <AuthProvider>
        <AuthGate>
          <RoleHomeRedirect />
        </AuthGate>
      </AuthProvider>
    </QueryProvider>
  );
}
