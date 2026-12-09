'use client';

import { Check, Copy, Key, Plus, Trash2 } from 'lucide-react';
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
import type { ApiKeyScope } from '@/constants/domain';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { ApiKeySummaryDto, CreatedApiKeyDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useApiKeyMutations, useApiKeys } from '../hooks/useApiKeys';
import { createApiKeyFormSchema } from '../schemas/apikey.schema';

export function ApiKeysView() {
  const { toast } = useToast();
  const keysQuery = useApiKeys();
  const { createKey, revokeKey } = useApiKeyMutations();

  const [createOpen, setCreateOpen] = useState(false);
  const [name, setName] = useState('');
  const [scope, setScope] = useState<ApiKeyScope>('ReadWrite');
  const [expiresAt, setExpiresAt] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [createdSecret, setCreatedSecret] = useState<CreatedApiKeyDto | null>(null);
  const [copied, setCopied] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<ApiKeySummaryDto | null>(null);

  const handleCreate = async () => {
    setErrors({});
    const parsed = createApiKeyFormSchema.safeParse({ name, scope, expiresAt });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }

    try {
      const res = await createKey.mutateAsync({
        name: parsed.data.name,
        scope: parsed.data.scope,
        expiresAt: parsed.data.expiresAt ? new Date(parsed.data.expiresAt).toISOString() : null,
      });
      setCreatedSecret(res.data);
      setCreateOpen(false);
      setName('');
      setExpiresAt('');
      toast('สร้าง API Key สำเร็จ — กรุณาคัดลอกกุญแจทันที', 'success');
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'สร้าง API Key ไม่สำเร็จ'), 'error');
    }
  };

  const handleCopySecret = async () => {
    if (!createdSecret?.plainTextKey) return;
    await navigator.clipboard.writeText(createdSecret.plainTextKey);
    setCopied(true);
    toast('คัดลอก API Key แล้ว', 'success');
    setTimeout(() => setCopied(false), 2000);
  };

  const handleRevoke = async () => {
    if (!revokeTarget) return;
    try {
      await revokeKey.mutateAsync(revokeTarget.id);
      toast(`เพิกถอน API Key "${revokeTarget.name}" สำเร็จ`, 'success');
      setRevokeTarget(null);
    } catch (err) {
      toast(extractErrorMessage(err, 'เพิกถอน API Key ไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<ApiKeySummaryDto>[] = [
    {
      header: 'ชื่อกุญแจ',
      accessor: (k) => (
        <div>
          <p className="font-semibold text-textPrimary">{k.name}</p>
          <p className="text-[11px] font-mono text-textMuted">{k.keyPrefix}…</p>
        </div>
      ),
    },
    {
      header: 'สิทธิ์ (Scope)',
      accessor: (k) => (
        <Badge variant={k.scope === 'ReadWrite' ? 'warning' : 'neutral'}>{k.scope}</Badge>
      ),
    },
    {
      header: 'สถานะ',
      accessor: (k) => (
        <Badge variant={k.revokedAt ? 'error' : 'success'}>
          {k.revokedAt ? 'Revoked' : 'Active'}
        </Badge>
      ),
    },
    {
      header: 'วันหมดอายุ',
      accessor: (k) => (
        <span className="font-mono text-[11px]">
          {k.expiresAt ? formatDateTime(k.expiresAt) : 'ไม่หมดอายุ'}
        </span>
      ),
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (k) =>
        !k.revokedAt ? (
          <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setRevokeTarget(k)}>
            เพิกถอน
          </Button>
        ) : null,
    },
  ];

  return (
    <div className="space-y-4">
      <PageHeader
        title="API Keys (M2M Data Plane)"
        description="สร้างและเพิกถอน API Key สำหรับระบบภายนอกเรียกใช้งาน SmkDoc API (X-Api-Key)"
        icon={Key}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setCreateOpen(true)}>
            สร้าง API Key
          </Button>
        }
      />

      <Table
        columns={columns}
        data={keysQuery.data?.data ?? []}
        keyExtractor={(k) => k.id}
        loading={keysQuery.isLoading}
        emptyMessage="ยังไม่มี API Key ในองค์กรนี้"
      />

      <Modal
        isOpen={createOpen}
        onClose={() => setCreateOpen(false)}
        title="สร้าง API Key ใหม่"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setCreateOpen(false)}>
              ยกเลิก
            </Button>
            <Button size="sm" loading={createKey.isPending} onClick={() => void handleCreate()}>
              สร้างกุญแจ
            </Button>
          </>
        }
      >
        <div className="space-y-3">
          <Input
            label="ชื่อเรียก"
            placeholder="erp-production-client"
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={errors.name}
          />
          <Select
            label="Scope"
            value={scope}
            onChange={(e) => setScope(e.target.value as ApiKeyScope)}
            options={[
              { value: 'ReadWrite', label: 'ReadWrite (สร้างเอกสารและจัดการข้อมูล)' },
              { value: 'ReadOnly', label: 'ReadOnly (อ่านและดาวน์โหลดเท่านั้น)' },
            ]}
          />
          <Input
            label="วันหมดอายุ (ไม่บังคับ)"
            type="datetime-local"
            value={expiresAt}
            onChange={(e) => setExpiresAt(e.target.value)}
          />
        </div>
      </Modal>

      <Modal
        isOpen={Boolean(createdSecret)}
        onClose={() => setCreatedSecret(null)}
        title="คัดลอก API Key (แสดงเพียงครั้งเดียว)"
        footer={
          <Button size="sm" onClick={() => setCreatedSecret(null)}>
            ฉันคัดลอกเก็บไว้แล้ว
          </Button>
        }
      >
        <div className="space-y-3">
          <p className="text-xs text-amber-800 bg-amber-50 border border-amber-200 rounded-sm p-2.5">
            ระบบจะไม่แสดงกุญแจฉบับเต็มนี้อีกครั้งหลังปิดหน้าต่าง กรุณาบันทึกไว้ใน Secret Manager ทันที
          </p>
          <div className="flex items-center gap-2 bg-surfaceSubtle border border-border rounded-sm p-2">
            <code className="flex-1 text-xs font-mono break-all text-textPrimary">
              {createdSecret?.plainTextKey}
            </code>
            <Button
              size="sm"
              variant="outline"
              icon={copied ? Check : Copy}
              onClick={() => void handleCopySecret()}
            >
              {copied ? 'คัดลอกแล้ว' : 'คัดลอก'}
            </Button>
          </div>
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(revokeTarget)}
        onClose={() => setRevokeTarget(null)}
        onConfirm={() => void handleRevoke()}
        title="ยืนยันการเพิกถอน API Key"
        message={`API Key "${revokeTarget?.name ?? ''}" จะหยุดทำงานทันทีหลังเพิกถอน ต้องการดำเนินการต่อหรือไม่?`}
        confirmLabel="เพิกถอนทันที"
        variant="danger"
      />
    </div>
  );
}
