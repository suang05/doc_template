'use client';

import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { ConflictBanner } from '@/components/ui/ConflictBanner';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { Select } from '@/components/ui/Select';
import { useToast } from '@/components/ui/Toast';
import { type DatabaseProvider, databaseProviders } from '@/constants/domain';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { DataConnectionDto } from '@/lib/api/types';
import { toFieldErrorMap } from '@/utils/zod';
import { useDataConnectionMutations } from '../hooks/useDataConnections';
import {
  createDataConnectionFormSchema,
  updateDataConnectionFormSchema,
} from '../schemas/dataconnection.schema';

interface ConnectionFormModalProps {
  isOpen: boolean;
  editing: DataConnectionDto | null;
  onClose: () => void;
  onConflictReload: () => void;
}

export function ConnectionFormModal({
  isOpen,
  editing,
  onClose,
  onConflictReload,
}: ConnectionFormModalProps) {
  const { toast } = useToast();
  const { createConnection, updateConnection } = useDataConnectionMutations();

  const [name, setName] = useState('');
  const [provider, setProvider] = useState<DatabaseProvider>('PostgreSQL');
  const [connectionString, setConnectionString] = useState('');
  const [rotateSecret, setRotateSecret] = useState(true);
  const [isActive, setIsActive] = useState(true);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [conflictMsg, setConflictMsg] = useState<string | null>(null);

  useEffect(() => {
    if (!isOpen) return;
    setName(editing?.name ?? '');
    setProvider((editing?.provider as DatabaseProvider) ?? 'PostgreSQL');
    setConnectionString('');
    setRotateSecret(!editing);
    setIsActive(editing?.isActive ?? true);
    setErrors({});
    setConflictMsg(null);
  }, [editing, isOpen]);

  const submitUpdate = async (target: DataConnectionDto): Promise<boolean> => {
    const parsed = updateDataConnectionFormSchema.safeParse({
      name,
      provider,
      connectionString: rotateSecret ? connectionString : undefined,
      isActive,
    });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return false;
    }
    const nextSecret = rotateSecret && connectionString.trim() ? connectionString.trim() : null;
    await updateConnection.mutateAsync({
      id: target.id,
      version: target.version,
      body: {
        name: parsed.data.name,
        provider: parsed.data.provider,
        connectionString: nextSecret,
        isActive: parsed.data.isActive,
      },
    });
    toast('อัปเดต Data Connection สำเร็จ', 'success');
    return true;
  };

  const submitCreate = async (): Promise<boolean> => {
    const parsed = createDataConnectionFormSchema.safeParse({ name, provider, connectionString });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return false;
    }
    await createConnection.mutateAsync(parsed.data);
    toast('สร้าง Data Connection สำเร็จ', 'success');
    return true;
  };

  const handleSaveError = (err: unknown) => {
    if (err instanceof ApiError && (err.status === 412 || err.status === 428)) {
      setConflictMsg(err.detail ?? 'ข้อมูลถูกแก้ไขโดยผู้ใช้อื่น กรุณาโหลดใหม่');
      return;
    }
    if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
      setErrors(err.fieldErrors);
    }
    toast(extractErrorMessage(err, 'บันทึก Data Connection ไม่สำเร็จ'), 'error');
  };

  const handleSave = async () => {
    setErrors({});
    setConflictMsg(null);
    try {
      const ok = editing ? await submitUpdate(editing) : await submitCreate();
      if (ok) onClose();
    } catch (err) {
      handleSaveError(err);
    }
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title={editing ? `แก้ไข Data Connection (v${editing.version})` : 'เพิ่ม Data Connection'}
      footer={
        <>
          <Button variant="ghost" size="sm" onClick={onClose}>
            ยกเลิก
          </Button>
          <Button
            size="sm"
            loading={createConnection.isPending || updateConnection.isPending}
            onClick={() => void handleSave()}
          >
            บันทึก
          </Button>
        </>
      }
    >
      <div className="space-y-3">
        {conflictMsg && (
          <ConflictBanner
            message={conflictMsg}
            onReload={() => {
              onConflictReload();
              onClose();
            }}
          />
        )}
        <Input
          label="ชื่อการเชื่อมต่อ"
          value={name}
          onChange={(e) => setName(e.target.value)}
          error={errors.name}
        />
        <Select
          label="Database Provider"
          value={provider}
          onChange={(e) => setProvider(e.target.value as DatabaseProvider)}
          options={databaseProviders.map((p) => ({ value: p, label: p }))}
        />
        {editing ? (
          <div className="space-y-2">
            <label className="flex items-center gap-1.5 text-xs text-textPrimary cursor-pointer">
              <input
                type="checkbox"
                checked={rotateSecret}
                onChange={(e) => {
                  setRotateSecret(e.target.checked);
                  if (!e.target.checked) setConnectionString('');
                }}
              />
              ต้องการเปลี่ยน Connection String ใหม่ (ไม่ติ๊กจะคงค่าเข้ารหัสเดิม)
            </label>
            {rotateSecret && (
              <Input
                label="Connection String ใหม่ (Read-Only User)"
                type="password"
                placeholder="Host=...;Database=...;Username=readonly;Password=..."
                value={connectionString}
                onChange={(e) => setConnectionString(e.target.value)}
                error={errors.connectionString}
              />
            )}
            <label className="flex items-center gap-1.5 text-xs text-textPrimary cursor-pointer">
              <input
                type="checkbox"
                checked={isActive}
                onChange={(e) => setIsActive(e.target.checked)}
              />
              เปิดใช้งานการเชื่อมต่อนี้
            </label>
          </div>
        ) : (
          <Input
            label="Connection String (Read-Only Account)"
            type="password"
            placeholder="Host=...;Database=...;Username=readonly;Password=..."
            value={connectionString}
            onChange={(e) => setConnectionString(e.target.value)}
            error={errors.connectionString}
          />
        )}
      </div>
    </Modal>
  );
}
