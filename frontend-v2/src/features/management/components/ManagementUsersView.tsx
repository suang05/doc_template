'use client';

import { Ban, CheckCircle2, Plus, ShieldCheck } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import type { SystemRole } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { UserSummaryDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useManagementUserMutations, useManagementUsers } from '../hooks/useManagement';
import { createManagementUserFormSchema } from '../schemas/management.schema';

export function ManagementUsersView() {
  const { toast } = useToast();
  const { user: currentUser } = useAuthContext();

  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [createOpen, setCreateOpen] = useState(false);
  const [email, setEmail] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [password, setPassword] = useState('');
  const [systemRole, setSystemRole] = useState<SystemRole>('User');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [toggleTarget, setToggleTarget] = useState<UserSummaryDto | null>(null);

  const listQuery = useManagementUsers({ search: search.trim() || undefined, page, pageSize: 20 });
  const { createUser, deactivateUser, activateUser } = useManagementUserMutations();

  const handleCreate = async () => {
    setErrors({});
    const parsed = createManagementUserFormSchema.safeParse({
      email,
      displayName,
      password,
      systemRole,
    });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }
    try {
      await createUser.mutateAsync(parsed.data);
      toast('สร้างบัญชีผู้ใช้แพลตฟอร์มสำเร็จ', 'success');
      setCreateOpen(false);
      setEmail('');
      setDisplayName('');
      setPassword('');
      setSystemRole('User');
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'สร้างบัญชีผู้ใช้ไม่สำเร็จ'), 'error');
    }
  };

  const handleConfirmToggle = async () => {
    if (!toggleTarget) return;
    try {
      if (toggleTarget.isActive) {
        await deactivateUser.mutateAsync(toggleTarget.id);
        toast(`ปิดการใช้งาน ${toggleTarget.email} และเพิกถอน Session แล้ว`, 'success');
      } else {
        await activateUser.mutateAsync(toggleTarget.id);
        toast(`เปิดใช้งาน ${toggleTarget.email} สำเร็จ`, 'success');
      }
      setToggleTarget(null);
    } catch (err) {
      toast(extractErrorMessage(err, 'เปลี่ยนสถานะผู้ใช้ไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<UserSummaryDto>[] = [
    {
      header: 'ผู้ใช้',
      accessor: (u) => (
        <div>
          <p className="font-semibold text-textPrimary">{u.displayName}</p>
          <p className="text-[11px] font-mono text-textMuted">{u.email}</p>
        </div>
      ),
    },
    {
      header: 'System Role',
      accessor: (u) => (
        <Badge variant={u.systemRole === 'SuperAdmin' ? 'warning' : 'neutral'}>
          {u.systemRole}
        </Badge>
      ),
    },
    {
      header: 'สถานะ',
      accessor: (u) => (
        <Badge variant={u.isActive ? 'success' : 'error'}>
          {u.isActive ? 'Active' : 'Inactive'}
        </Badge>
      ),
    },
    {
      header: 'สร้างเมื่อ',
      accessor: (u) => <span className="font-mono text-[11px]">{formatDateTime(u.createdAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (u) => {
        const isSelf = currentUser?.id === u.id;
        return (
          <Button
            size="sm"
            variant="ghost"
            disabled={isSelf && u.isActive}
            icon={u.isActive ? Ban : CheckCircle2}
            onClick={() => setToggleTarget(u)}
          >
            {u.isActive ? 'ปิดใช้งาน' : 'เปิดใช้งาน'}
          </Button>
        );
      },
    },
  ];

  const meta = listQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="ผู้ใช้แพลตฟอร์ม (Platform Users)"
        description="จัดการบัญชีผู้ใช้ระดับแพลตฟอร์ม สร้างบัญชีใหม่ และปิด/เปิดการใช้งาน (เพิกถอน JWT & Refresh Token ทันที)"
        icon={ShieldCheck}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setCreateOpen(true)}>
            สร้างผู้ใช้ใหม่
          </Button>
        }
      />

      <div className="max-w-sm">
        <Input
          placeholder="ค้นหาอีเมลหรือชื่อผู้ใช้..."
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
        keyExtractor={(u) => u.id}
        loading={listQuery.isLoading}
        emptyMessage="ไม่พบบัญชีผู้ใช้"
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
        title="สร้างผู้ใช้แพลตฟอร์มใหม่"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setCreateOpen(false)}>
              ยกเลิก
            </Button>
            <Button size="sm" loading={createUser.isPending} onClick={() => void handleCreate()}>
              สร้างบัญชี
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
          <Input
            label="ชื่อแสดงผล"
            value={displayName}
            onChange={(e) => setDisplayName(e.target.value)}
            error={errors.displayName}
          />
          <Input
            label="รหัสผ่านเริ่มต้น"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            error={errors.password}
          />
          <Select
            label="System Role"
            value={systemRole}
            onChange={(e) => setSystemRole(e.target.value as SystemRole)}
            options={[
              { value: 'User', label: 'User (ผู้ใช้ทั่วไปในองค์กร)' },
              { value: 'SuperAdmin', label: 'SuperAdmin (ผู้ดูแลแพลตฟอร์ม)' },
            ]}
          />
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(toggleTarget)}
        onClose={() => setToggleTarget(null)}
        onConfirm={() => void handleConfirmToggle()}
        title={toggleTarget?.isActive ? 'ยืนยันปิดการใช้งานผู้ใช้' : 'ยืนยันเปิดใช้งานผู้ใช้'}
        message={
          toggleTarget?.isActive
            ? `บัญชี "${toggleTarget.email}" จะถูกเพิกถอน Refresh Token และไม่สามารถเข้าสู่ระบบได้ทันที ต้องการดำเนินการต่อหรือไม่?`
            : `ต้องการเปิดใช้งานบัญชี "${toggleTarget?.email ?? ''}" อีกครั้งใช่หรือไม่?`
        }
        confirmLabel={toggleTarget?.isActive ? 'ปิดใช้งาน' : 'เปิดใช้งาน'}
        variant={toggleTarget?.isActive ? 'danger' : 'warning'}
      />
    </div>
  );
}
