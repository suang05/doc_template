'use client';

import { Plus, Trash2, Users } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import type { TenantRole } from '@/constants/domain';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { TenantMemberDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useTenantUserMutations, useTenantUsers } from '../hooks/useUsers';
import { addTenantUserFormSchema } from '../schemas/users.schema';

export function UsersView() {
  const { toast } = useToast();
  const usersQuery = useTenantUsers();
  const { addUser, removeUser } = useTenantUserMutations();

  const [addOpen, setAddOpen] = useState(false);
  const [email, setEmail] = useState('');
  const [tenantRole, setTenantRole] = useState<TenantRole>('Author');
  const [displayName, setDisplayName] = useState('');
  const [initialPassword, setInitialPassword] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [removeTarget, setRemoveTarget] = useState<TenantMemberDto | null>(null);

  const handleAdd = async () => {
    setErrors({});
    const parsed = addTenantUserFormSchema.safeParse({
      email,
      tenantRole,
      displayName: displayName.trim() || undefined,
      initialPassword: initialPassword.trim() || undefined,
    });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }

    try {
      await addUser.mutateAsync({
        email: parsed.data.email,
        tenantRole: parsed.data.tenantRole,
        displayName: parsed.data.displayName ?? null,
        initialPassword: parsed.data.initialPassword ?? null,
      });
      toast('เพิ่มสมาชิกองค์กรสำเร็จ', 'success');
      setAddOpen(false);
      setEmail('');
      setDisplayName('');
      setInitialPassword('');
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'เพิ่มสมาชิกไม่สำเร็จ'), 'error');
    }
  };

  const handleRemove = async () => {
    if (!removeTarget) return;
    try {
      await removeUser.mutateAsync(removeTarget.userId);
      toast(`นำ "${removeTarget.email}" ออกจากองค์กรแล้ว`, 'success');
      setRemoveTarget(null);
    } catch (err) {
      toast(extractErrorMessage(err, 'นำสมาชิกออกไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<TenantMemberDto>[] = [
    {
      header: 'สมาชิก',
      accessor: (m) => (
        <div>
          <p className="font-semibold text-textPrimary">{m.displayName}</p>
          <p className="text-[11px] font-mono text-textMuted">{m.email}</p>
        </div>
      ),
    },
    {
      header: 'บทบาท (Tenant Role)',
      accessor: (m) => (
        <Badge variant={m.tenantRole === 'Admin' ? 'warning' : 'neutral'}>{m.tenantRole}</Badge>
      ),
    },
    {
      header: 'สถานะบัญชี',
      accessor: (m) => (
        <Badge variant={m.isActive ? 'success' : 'error'}>
          {m.isActive ? 'Active' : 'Inactive'}
        </Badge>
      ),
    },
    {
      header: 'เข้าร่วมเมื่อ',
      accessor: (m) => <span className="font-mono text-[11px]">{formatDateTime(m.joinedAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (m) => (
        <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setRemoveTarget(m)}>
          นำออก
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <PageHeader
        title="สมาชิกองค์กร (Tenant Users)"
        description="จัดการสิทธิ์ผู้ใช้งานภายในองค์กรนี้ (Admin, Author, Viewer)"
        icon={Users}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setAddOpen(true)}>
            เพิ่มสมาชิก
          </Button>
        }
      />

      <Table
        columns={columns}
        data={usersQuery.data?.data ?? []}
        keyExtractor={(m) => m.userId}
        loading={usersQuery.isLoading}
        emptyMessage="ยังไม่มีสมาชิกในองค์กรนี้"
      />

      <Modal
        isOpen={addOpen}
        onClose={() => setAddOpen(false)}
        title="เพิ่มสมาชิกเข้าสู่องค์กร"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setAddOpen(false)}>
              ยกเลิก
            </Button>
            <Button size="sm" loading={addUser.isPending} onClick={() => void handleAdd()}>
              บันทึก
            </Button>
          </>
        }
      >
        <div className="space-y-3">
          <Input
            label="อีเมล"
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            error={errors.email}
          />
          <Select
            label="บทบาท (Tenant Role)"
            value={tenantRole}
            onChange={(e) => setTenantRole(e.target.value as TenantRole)}
            options={[
              { value: 'Admin', label: 'Admin (จัดการทั้งหมดในองค์กร)' },
              { value: 'Author', label: 'Author (ออกแบบแม่แบบ ฟอนต์ และ Datasources)' },
              { value: 'Viewer', label: 'Viewer (สร้างเอกสารและติดตาม Batch Jobs)' },
            ]}
          />
          <Input
            label="ชื่อแสดงผล (จำเป็นหากยังไม่มีบัญชี)"
            value={displayName}
            onChange={(e) => setDisplayName(e.target.value)}
            error={errors.displayName}
          />
          <Input
            label="รหัสผ่านเริ่มต้น (จำเป็นหากยังไม่มีบัญชี)"
            type="password"
            value={initialPassword}
            onChange={(e) => setInitialPassword(e.target.value)}
            error={errors.initialPassword}
          />
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(removeTarget)}
        onClose={() => setRemoveTarget(null)}
        onConfirm={() => void handleRemove()}
        title="ยืนยันการนำสมาชิกออก"
        message={`ต้องการถอดสิทธิ์ของ "${removeTarget?.email ?? ''}" ออกจากองค์กรนี้ใช่หรือไม่?`}
        confirmLabel="นำออก"
        variant="danger"
      />
    </div>
  );
}
