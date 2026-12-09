'use client';

import { ArrowLeft, ShieldAlert } from 'lucide-react';
import { useRouter } from 'next/navigation';
import type React from 'react';
import { useAuthContext } from '@/contexts/AuthContext';

export const SupportModeBanner: React.FC = () => {
  const router = useRouter();
  const { isSuperAdmin, tenantId, tenantName, clearActiveTenant } = useAuthContext();

  if (!isSuperAdmin || !tenantId) return null;

  const handleExit = async () => {
    await clearActiveTenant();
    router.push('/management/tenants');
    router.refresh();
  };

  return (
    <div
      role="status"
      className="bg-amber-50 border-b border-amber-200 px-3 py-1.5 flex items-center justify-between gap-2 text-xs text-amber-900 shrink-0"
    >
      <div className="flex items-center gap-2 min-w-0">
        <ShieldAlert className="w-4 h-4 text-amber-600 shrink-0" />
        <span className="font-semibold">Audited SuperAdmin Support Mode</span>
        <span className="text-amber-700 truncate">
          กำลังปฏิบัติงานภายในองค์กร: <strong>{tenantName || tenantId}</strong> (ทุกการเปลี่ยนแปลงถูกบันทึกใน
          Audit Log)
        </span>
      </div>
      <button
        type="button"
        onClick={() => void handleExit()}
        className="inline-flex items-center gap-1 px-2 py-0.5 rounded-sm bg-amber-100 hover:bg-amber-200 text-amber-950 font-medium text-[11px] transition-colors shrink-0 cursor-pointer"
      >
        <ArrowLeft className="w-3 h-3" />
        กลับ Control Plane
      </button>
    </div>
  );
};
