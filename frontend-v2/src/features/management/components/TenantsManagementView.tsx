'use client';

import { ArrowRight, Ban, Building2, CheckCircle2, Plus, Settings2 } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { useAuthContext } from '@/contexts/AuthContext';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { TenantSummaryDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useManagementTenantMutations, useManagementTenants } from '../hooks/useManagement';
import { createTenantFormSchema } from '../schemas/management.schema';
import { TenantConfigModal } from './TenantConfigModal';

export function TenantsManagementView() {
  const router = useRouter();
  const { toast } = useToast();
  const { switchTenant } = useAuthContext();

  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [createOpen, setCreateOpen] = useState(false);
  const [slug, setSlug] = useState('');
  const [name, setName] = useState('');
  const [formErrors, setFormErrors] = useState<Record<string, string>>({});
  const [configTenantId, setConfigTenantId] = useState<string | null>(null);
  const [toggleTarget, setToggleTarget] = useState<TenantSummaryDto | null>(null);

  const listQuery = useManagementTenants({ search: search.trim() || undefined, page, pageSize });
  const { createTenant, suspendTenant, activateTenant } = useManagementTenantMutations();

  const handleCreate = async () => {
    setFormErrors({});
    const parsed = createTenantFormSchema.safeParse({ slug, name });
    if (!parsed.success) {
      setFormErrors(toFieldErrorMap(parsed.error));
      return;
    }
    try {
      await createTenant.mutateAsync(parsed.data);
      toast('สร้างองค์กรใหม่สำเร็จ', 'success');
      setCreateOpen(false);
      setSlug('');
      setName('');
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setFormErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'สร้างองค์กรไม่สำเร็จ'), 'error');
    }
  };

  const handleConfirmToggle = async () => {
    if (!toggleTarget) return;
    try {
      if (toggleTarget.status === 'Active') {
        await suspendTenant.mutateAsync(toggleTarget.id);
        toast(`ระงับการใช้งาน ${toggleTarget.name} สำเร็จ`, 'success');
      } else {
        await activateTenant.mutateAsync(toggleTarget.id);
        toast(`เปิดใช้งาน ${toggleTarget.name} สำเร็จ`, 'success');
      }
      setToggleTarget(null);
    } catch (err) {
      toast(extractErrorMessage(err, 'เปลี่ยนสถานะไม่สำเร็จ'), 'error');
    }
  };

  const handleEnterSupportMode = async (tenant: TenantSummaryDto) => {
    try {
      await switchTenant(tenant.id);
      router.push('/templates');
      router.refresh();
    } catch (err) {
      toast(extractErrorMessage(err, 'ไม่สามารถเข้าสู่องค์กรได้'), 'error');
    }
  };

  const columns: Column<TenantSummaryDto>[] = [
    {
      header: 'องค์กร (Tenant)',
      accessor: (t) => (
        <div>
          <p className="font-semibold text-textPrimary">{t.name}</p>
          <p className="text-[11px] font-mono text-textMuted">{t.slug}</p>
        </div>
      ),
    },
    {
      header: 'สถานะ',
      accessor: (t) => (
        <Badge variant={t.status === 'Active' ? 'success' : 'error'}>{t.status}</Badge>
      ),
    },
    {
      header: 'สร้างเมื่อ',
      accessor: (t) => <span className="font-mono text-[11px]">{formatDateTime(t.createdAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (t) => (
        <div className="inline-flex items-center gap-1.5">
          <Button
            size="sm"
            variant="outline"
            icon={Settings2}
            onClick={() => setConfigTenantId(t.id)}
          >
            ตั้งค่า/โควตา
          </Button>
          {t.status === 'Active' && (
            <Button
              size="sm"
              variant="ghost"
              icon={ArrowRight}
              onClick={() => void handleEnterSupportMode(t)}
            >
              เข้า Support
            </Button>
          )}
          <Button
            size="sm"
            variant="ghost"
            icon={t.status === 'Active' ? Ban : CheckCircle2}
            onClick={() => setToggleTarget(t)}
          >
            {t.status === 'Active' ? 'ระงับ' : 'เปิดใช้'}
          </Button>
        </div>
      ),
    },
  ];

  const meta = listQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="จัดการองค์กร (Tenants)"
        description="Control Plane — สร้างองค์กร ตั้งค่าโควตา Webhook Egress และระงับ/เปิดใช้งาน (SuperAdmin)"
        icon={Building2}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setCreateOpen(true)}>
            สร้างองค์กรใหม่
          </Button>
        }
      />

      <div className="flex items-center gap-2 max-w-sm">
        <Input
          placeholder="ค้นหาชื่อหรือ slug องค์กร..."
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
        />
      </div>

      <Table
        columns={columns}
        data={listQuery.data?.data ?? []}
        keyExtractor={(t) => t.id}
        loading={listQuery.isLoading}
        emptyMessage="ยังไม่มีองค์กรในระบบ"
      />

      {meta && meta.totalPages > 1 && (
        <Pagination
          page={meta.page}
          totalPages={meta.totalPages}
          total={meta.totalCount}
          onPageChange={setPage}
        />
      )}

      <Modal
        isOpen={createOpen}
        onClose={() => setCreateOpen(false)}
        title="สร้างองค์กรใหม่ (Create Tenant)"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setCreateOpen(false)}>
              ยกเลิก
            </Button>
            <Button size="sm" loading={createTenant.isPending} onClick={() => void handleCreate()}>
              สร้างองค์กร
            </Button>
          </>
        }
      >
        <div className="space-y-3">
          <Input
            label="Tenant Slug (URL-safe)"
            placeholder="acme-insurance"
            value={slug}
            onChange={(e) => setSlug(e.target.value)}
            error={formErrors.slug}
          />
          <Input
            label="ชื่อองค์กร"
            placeholder="Acme Insurance Co., Ltd."
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={formErrors.name}
          />
        </div>
      </Modal>

      <TenantConfigModal tenantId={configTenantId} onClose={() => setConfigTenantId(null)} />

      <ConfirmModal
        isOpen={Boolean(toggleTarget)}
        onClose={() => setToggleTarget(null)}
        onConfirm={() => void handleConfirmToggle()}
        title={toggleTarget?.status === 'Active' ? 'ยืนยันระงับองค์กร' : 'ยืนยันเปิดใช้งานองค์กร'}
        message={`ต้องการ${toggleTarget?.status === 'Active' ? 'ระงับ' : 'เปิดใช้งาน'}องค์กร "${toggleTarget?.name ?? ''}" ใช่หรือไม่?`}
        confirmLabel={toggleTarget?.status === 'Active' ? 'ระงับองค์กร' : 'เปิดใช้งาน'}
        variant={toggleTarget?.status === 'Active' ? 'danger' : 'warning'}
      />
    </div>
  );
}
