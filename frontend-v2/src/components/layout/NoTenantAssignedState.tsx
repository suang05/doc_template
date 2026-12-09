'use client';

import { Building2, LogOut, RefreshCw } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { Button } from '@/components/ui/Button';
import { useAuthContext } from '@/contexts/AuthContext';

export function NoTenantAssignedState() {
  const router = useRouter();
  const { user, logout } = useAuthContext();

  return (
    <div className="min-h-[60vh] flex items-center justify-center px-4">
      <div className="max-w-md w-full bg-surface border border-border rounded-sm p-6 text-center space-y-4">
        <div className="inline-flex items-center justify-center w-11 h-11 rounded-sm bg-amber-50 border border-amber-200 text-amber-600">
          <Building2 className="w-5 h-5" />
        </div>
        <div className="space-y-1">
          <h2 className="text-sm font-semibold text-textPrimary">
            บัญชีของคุณยังไม่ได้รับมอบหมายองค์กร (Tenant)
          </h2>
          <p className="text-xs text-textMuted leading-relaxed">
            บัญชี <strong className="font-mono">{user?.email ?? ''}</strong>{' '}
            ยังไม่มีสิทธิ์เข้าถึงองค์กรใดในระบบ กรุณาติดต่อผู้ดูแลองค์กรหรือ SuperAdmin เพื่อเพิ่มสิทธิ์
          </p>
        </div>
        <div className="flex items-center justify-center gap-2 pt-1">
          <Button size="sm" variant="outline" icon={RefreshCw} onClick={() => router.refresh()}>
            ตรวจสอบสิทธิ์อีกครั้ง
          </Button>
          <Button size="sm" variant="ghost" icon={LogOut} onClick={() => void logout()}>
            ออกจากระบบ
          </Button>
        </div>
      </div>
    </div>
  );
}
