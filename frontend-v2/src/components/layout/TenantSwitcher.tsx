'use client';

import { useQuery } from '@tanstack/react-query';
import { Building2, Check, ChevronDown, Loader2, ShieldAlert } from 'lucide-react';
import { useRouter } from 'next/navigation';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { useToast } from '@/components/ui/Toast';
import { useAuthContext } from '@/contexts/AuthContext';
import { apiClient, buildTypedApiUrl, extractErrorMessage } from '@/lib/api/client';
import type {
  ApiEnvelope,
  PagedEnvelope,
  TenantSummaryDto,
  UserTenantMembershipDto,
} from '@/lib/api/types';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';

interface TenantOption {
  id: string;
  name: string;
  slug: string;
  roleLabel: string;
  status: string;
}

function buildTenantOptions(
  memberships: UserTenantMembershipDto[],
  mgmtTenants: TenantSummaryDto[],
  isSuperAdmin: boolean,
): TenantOption[] {
  const map = new Map<string, TenantOption>();
  for (const m of memberships) {
    map.set(m.tenantId, {
      id: m.tenantId,
      name: m.tenantName,
      slug: m.tenantSlug,
      roleLabel: m.tenantRole,
      status: m.tenantStatus,
    });
  }
  if (!isSuperAdmin) return Array.from(map.values());
  for (const t of mgmtTenants) {
    if (!map.has(t.id) && t.status === 'Active') {
      map.set(t.id, {
        id: t.id,
        name: t.name,
        slug: t.slug,
        roleLabel: 'Support',
        status: t.status,
      });
    }
  }
  return Array.from(map.values());
}

export const TenantSwitcher: React.FC = () => {
  const router = useRouter();
  const { toast } = useToast();
  const {
    tenantId,
    tenantName,
    tenantRole,
    systemRole,
    isSuperAdmin,
    isAuthenticated,
    hasUnsavedChanges,
    switchTenant,
    clearActiveTenant,
  } = useAuthContext();

  const [open, setOpen] = useState(false);
  const [switching, setSwitching] = useState(false);
  const [pendingTargetId, setPendingTargetId] = useState<string | null>(null);
  const [pendingReturnMgmt, setPendingReturnMgmt] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);

  const membershipsQuery = useQuery({
    queryKey: ['auth', 'me-tenants'],
    queryFn: () =>
      apiClient<ApiEnvelope<UserTenantMembershipDto[]>>(
        buildTypedApiUrl('/api/v1/auth/me/tenants'),
      ),
    enabled: isAuthenticated,
    staleTime: 60_000,
  });

  const mgmtTenantsQuery = useQuery({
    queryKey: ['management', 'tenants', 'switcher'],
    queryFn: () =>
      apiClient<PagedEnvelope<TenantSummaryDto>>(
        buildTypedApiUrl('/api/v1/management/tenants', { query: { page: 1, pageSize: 100 } }),
      ),
    enabled: isAuthenticated && isSuperAdmin,
    staleTime: 60_000,
  });

  useEffect(() => {
    const onOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    if (open) document.addEventListener('mousedown', onOutside);
    return () => document.removeEventListener('mousedown', onOutside);
  }, [open]);

  const options = buildTenantOptions(
    membershipsQuery.data?.data ?? [],
    mgmtTenantsQuery.data?.data ?? [],
    isSuperAdmin,
  );
  const activeOption = options.find((o) => o.id === tenantId);

  const executeSwitch = async (nextTenantId: string) => {
    setSwitching(true);
    try {
      const switched = await switchTenant(nextTenantId);
      setOpen(false);
      router.push(
        resolveHomeRoute({
          systemRole,
          tenantRole: switched.tenantRole,
          tenantId: switched.tenantId,
        }),
      );
      router.refresh();
    } catch (err) {
      toast(extractErrorMessage(err, 'ไม่สามารถสลับองค์กรได้'), 'error');
    } finally {
      setSwitching(false);
      setPendingTargetId(null);
    }
  };

  const executeReturnManagement = async () => {
    setSwitching(true);
    try {
      await clearActiveTenant();
      setOpen(false);
      router.push('/management/tenants');
      router.refresh();
    } finally {
      setSwitching(false);
      setPendingReturnMgmt(false);
    }
  };

  const handleSelectTenant = (nextTenantId: string) => {
    if (nextTenantId === tenantId) {
      setOpen(false);
      return;
    }
    if (hasUnsavedChanges) {
      setPendingTargetId(nextTenantId);
      setOpen(false);
      return;
    }
    void executeSwitch(nextTenantId);
  };

  const handleReturnControlPlane = () => {
    if (hasUnsavedChanges) {
      setPendingReturnMgmt(true);
      setOpen(false);
      return;
    }
    void executeReturnManagement();
  };

  const label = activeOption?.name ?? tenantName ?? (isSuperAdmin ? 'Control Plane' : 'เลือกองค์กร');

  return (
    <div className="relative" ref={containerRef}>
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        disabled={switching}
        className="flex items-center gap-1.5 bg-surfaceSubtle border border-border rounded-sm px-2.5 py-1 text-xs text-textPrimary hover:border-slate-300 transition-colors cursor-pointer"
        aria-label="สลับองค์กร (Tenant Switcher)"
      >
        {switching ? (
          <Loader2 className="w-3.5 h-3.5 animate-spin text-primary" />
        ) : (
          <Building2 className="w-3.5 h-3.5 text-primary shrink-0" />
        )}
        <span className="max-w-[160px] truncate font-medium">{label}</span>
        {tenantRole && tenantId && (
          <span className="px-1 py-0.2 rounded-xs bg-primaryLight text-primaryDark text-[9px] font-semibold">
            {isSuperAdmin ? 'SA' : tenantRole}
          </span>
        )}
        <ChevronDown className="w-3 h-3 text-textMuted shrink-0" />
      </button>

      {open && (
        <div className="absolute right-0 mt-1 w-64 bg-surface border border-border rounded-sm shadow-md z-50 overflow-hidden">
          <div className="px-3 py-2 border-b border-border bg-surfaceSubtle">
            <p className="text-[10px] font-semibold uppercase tracking-wider text-textMuted">
              องค์กรที่เข้าถึงได้ (Tenants)
            </p>
          </div>
          <div className="max-h-64 overflow-y-auto py-1">
            {isSuperAdmin && (
              <button
                type="button"
                onClick={handleReturnControlPlane}
                className="w-full px-3 py-2 text-left text-xs flex items-center justify-between hover:bg-surfaceSubtle border-b border-border/60 cursor-pointer"
              >
                <span className="flex items-center gap-1.5 font-semibold text-primaryDark">
                  <ShieldAlert className="w-3.5 h-3.5" />
                  Control Plane (Global)
                </span>
                {!tenantId && <Check className="w-3.5 h-3.5 text-primary" />}
              </button>
            )}
            {options.length === 0 ? (
              <p className="px-3 py-3 text-xs text-textMuted text-center">ไม่พบองค์กรที่ใช้งานได้</p>
            ) : (
              options.map((opt) => (
                <button
                  key={opt.id}
                  type="button"
                  onClick={() => handleSelectTenant(opt.id)}
                  className="w-full px-3 py-1.5 text-left text-xs flex items-center justify-between hover:bg-surfaceSubtle cursor-pointer"
                >
                  <div className="min-w-0 pr-2">
                    <p className="font-medium text-textPrimary truncate">{opt.name}</p>
                    <p className="text-[10px] font-mono text-textMuted truncate">{opt.slug}</p>
                  </div>
                  <div className="flex items-center gap-1.5 shrink-0">
                    <span className="px-1.5 py-0.5 rounded-xs text-[9px] font-semibold bg-slate-100 text-textSecondary">
                      {opt.roleLabel}
                    </span>
                    {opt.id === tenantId && <Check className="w-3.5 h-3.5 text-primary" />}
                  </div>
                </button>
              ))
            )}
          </div>
        </div>
      )}

      <ConfirmModal
        isOpen={pendingTargetId !== null || pendingReturnMgmt}
        onClose={() => {
          setPendingTargetId(null);
          setPendingReturnMgmt(false);
        }}
        onConfirm={() => {
          if (pendingTargetId) {
            void executeSwitch(pendingTargetId);
          } else if (pendingReturnMgmt) {
            void executeReturnManagement();
          }
        }}
        title="มีการแก้ไขที่ยังไม่ได้บันทึก"
        message="คุณมีข้อมูลที่ยังไม่ได้บันทึกในหน้าปัจจุบัน หากสลับองค์กรตอนนี้ข้อมูลที่ยังไม่ได้บันทึกจะหายไป ต้องการดำเนินการต่อหรือไม่?"
        confirmLabel="สลับองค์กร"
        variant="warning"
      />
    </div>
  );
};
