'use client';

import { Loader2 } from 'lucide-react';
import type React from 'react';
import { AppShell } from '@/components/layout/AppShell';
import { useAuthContext } from '@/contexts/AuthContext';
import { LoginView } from './LoginView';
import { SessionWarningModal } from './SessionWarningModal';

export interface AuthGateProps {
  children: React.ReactNode;
  showSupportBanner?: boolean;
}

export function AuthGate({ children, showSupportBanner = true }: AuthGateProps) {
  const { isAuthenticated, isLoading, sessionExpiring, logout, extendSession } = useAuthContext();

  if (isLoading) {
    return (
      <div className="min-h-screen bg-canvas flex items-center justify-center">
        <Loader2 className="w-5 h-5 animate-spin text-primary" />
      </div>
    );
  }

  if (!isAuthenticated) {
    return <LoginView />;
  }

  return (
    <>
      {sessionExpiring && (
        <SessionWarningModal onExtend={() => void extendSession()} onLogout={() => void logout()} />
      )}
      <AppShell showSupportBanner={showSupportBanner}>{children}</AppShell>
    </>
  );
}
