'use client';

import { Home, ShieldOff } from 'lucide-react';
import Link from 'next/link';
import type React from 'react';
import type { TenantRole } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';
import { isSuperAdmin as checkSuperAdmin, hasTenantRole } from '@/lib/rbac';
import { buttonVariants } from './Button';

interface RequireRoleProps {
  minRole?: TenantRole;
  superAdminOnly?: boolean;
  children: React.ReactNode;
  fallback?: React.ReactNode;
}

function AccessDenied({ message, homeHref }: { message?: string; homeHref: string }) {
  return (
    <div className="flex h-full items-center justify-center pt-20">
      <div className="text-center space-y-3">
        <div className="inline-flex items-center justify-center w-10 h-10 rounded-sm bg-red-50 border border-red-200">
          <ShieldOff className="w-5 h-5 text-red-500" />
        </div>
        <div className="space-y-1">
          <h3 className="text-sm font-semibold text-textPrimary">ไม่มีสิทธิ์เข้าถึง</h3>
          <p className="text-xs text-textMuted">{message || 'บัญชีของคุณไม่มีสิทธิ์ดูหน้านี้'}</p>
        </div>
        <div className="pt-1">
          <Link href={homeHref} className={buttonVariants({ variant: 'outline', size: 'sm' })}>
            <Home className="w-3.5 h-3.5" aria-hidden="true" />
            <span>กลับหน้าหลักของคุณ</span>
          </Link>
        </div>
      </div>
    </div>
  );
}

export function RequireRole({
  minRole = 'Viewer',
  superAdminOnly = false,
  children,
  fallback,
}: RequireRoleProps) {
  const { tenantRole, systemRole, tenantId } = useAuthContext();
  const homeHref = resolveHomeRoute({ systemRole, tenantRole, tenantId });

  if (superAdminOnly && !checkSuperAdmin(systemRole)) {
    return (
      <>
        {fallback ?? (
          <AccessDenied
            homeHref={homeHref}
            message="หน้านี้จำกัดเฉพาะผู้ดูแลแพลตฟอร์มระดับ SuperAdmin เท่านั้น"
          />
        )}
      </>
    );
  }

  if (!superAdminOnly && !hasTenantRole(tenantRole, minRole, systemRole)) {
    return <>{fallback ?? <AccessDenied homeHref={homeHref} />}</>;
  }

  return <>{children}</>;
}
