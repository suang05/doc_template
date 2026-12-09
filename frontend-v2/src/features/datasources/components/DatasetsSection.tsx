'use client';

import { Pencil, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { ConflictBanner } from '@/components/ui/ConflictBanner';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { DatasetDto } from '@/lib/api/types';
import { toFieldErrorMap } from '@/utils/zod';
import { useDataConnections } from '../hooks/useDataConnections';
import { useDatasetMutations, useDatasets } from '../hooks/useDatasets';
import { datasetFormSchema } from '../schemas/dataset.schema';

export function DatasetsSection() {
  const { toast } = useToast();
  const datasetsQuery = useDatasets();
  const connectionsQuery = useDataConnections();
  const { createDataset, updateDataset, deleteDataset } = useDatasetMutations();

  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<DatasetDto | null>(null);
  const [dataConnectionId, setDataConnectionId] = useState('');
  const [alias, setAlias] = useState('');
  const [name, setName] = useState('');
  const [sqlQueryTemplate, setSqlQueryTemplate] = useState('');
  const [parameterSchema, setParameterSchema] = useState('{}');
  const [cacheTtlSeconds, setCacheTtlSeconds] = useState('300');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [conflictMsg, setConflictMsg] = useState<string | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<DatasetDto | null>(null);

  const connections = connectionsQuery.data?.data ?? [];

  const openCreate = () => {
    setEditing(null);
    setDataConnectionId(connections[0]?.id ?? '');
    setAlias('');
    setName('');
    setSqlQueryTemplate('SELECT * FROM orders WHERE order_id = @orderId');
    setParameterSchema('{"type":"object","properties":{"orderId":{"type":"string"}}}');
    setCacheTtlSeconds('300');
    setErrors({});
    setConflictMsg(null);
    setModalOpen(true);
  };

  const openEdit = (item: DatasetDto) => {
    setEditing(item);
    setDataConnectionId(item.dataConnectionId);
    setAlias(item.alias);
    setName(item.name);
    setSqlQueryTemplate(item.sqlQueryTemplate);
    setParameterSchema(item.parameterSchema ?? '{}');
    setCacheTtlSeconds(String(item.cacheTtlSeconds));
    setErrors({});
    setConflictMsg(null);
    setModalOpen(true);
  };

  const handleSaveError = (err: unknown) => {
    if (err instanceof ApiError && (err.status === 412 || err.status === 428)) {
      setConflictMsg(err.detail ?? 'Dataset ถูกแก้ไขโดยผู้ใช้อื่น กรุณาโหลดใหม่');
      return;
    }
    if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
      setErrors(err.fieldErrors);
    }
    toast(extractErrorMessage(err, 'บันทึก Dataset ไม่สำเร็จ'), 'error');
  };

  const handleSave = async () => {
    setErrors({});
    setConflictMsg(null);
    const parsed = datasetFormSchema.safeParse({
      dataConnectionId,
      alias,
      name,
      sqlQueryTemplate,
      parameterSchema,
      cacheTtlSeconds,
    });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }

    const basePayload = {
      dataConnectionId: parsed.data.dataConnectionId,
      name: parsed.data.name,
      sqlQueryTemplate: parsed.data.sqlQueryTemplate,
      parameterSchema: parsed.data.parameterSchema?.trim() || null,
      cacheTtlSeconds: parsed.data.cacheTtlSeconds,
    };

    try {
      if (editing) {
        await updateDataset.mutateAsync({
          id: editing.id,
          version: editing.version,
          body: basePayload,
        });
        toast('อัปเดต Dataset สำเร็จ', 'success');
      } else {
        await createDataset.mutateAsync({ ...basePayload, alias: parsed.data.alias });
        toast('สร้าง Dataset สำเร็จ', 'success');
      }
      setModalOpen(false);
    } catch (err) {
      handleSaveError(err);
    }
  };

  const columns: Column<DatasetDto>[] = [
    {
      header: 'Alias / ชื่อ Dataset',
      accessor: (d) => (
        <div>
          <p className="font-semibold text-textPrimary">{d.name}</p>
          <p className="text-[11px] font-mono text-primary">{d.alias}</p>
        </div>
      ),
    },
    {
      header: 'Cache TTL',
      accessor: (d) => <span className="font-mono text-xs">{d.cacheTtlSeconds}s</span>,
    },
    {
      header: 'Version',
      accessor: (d) => <span className="font-mono text-xs text-textMuted">v{d.version}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (d) => (
        <div className="inline-flex items-center gap-1">
          <Button size="sm" variant="ghost" icon={Pencil} onClick={() => openEdit(d)}>
            แก้ไข
          </Button>
          <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleteTarget(d)}>
            ลบ
          </Button>
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-3">
      <div className="flex justify-end">
        <Button size="sm" icon={Plus} onClick={openCreate} disabled={connections.length === 0}>
          สร้าง Dataset
        </Button>
      </div>

      <Table
        columns={columns}
        data={datasetsQuery.data?.data ?? []}
        keyExtractor={(d) => d.id}
        loading={datasetsQuery.isLoading}
        emptyMessage="ยังไม่มี Dataset (สร้าง Data Connection ก่อนเพื่อเพิ่ม Dataset)"
      />

      <Modal
        isOpen={modalOpen}
        onClose={() => setModalOpen(false)}
        title={
          editing ? `แก้ไข Dataset: ${editing.alias} (v${editing.version})` : 'สร้าง Dataset ใหม่'
        }
        maxWidth="lg"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setModalOpen(false)}>
              ยกเลิก
            </Button>
            <Button
              size="sm"
              loading={createDataset.isPending || updateDataset.isPending}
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
                void datasetsQuery.refetch();
                setModalOpen(false);
              }}
            />
          )}
          <Select
            label="Data Connection"
            value={dataConnectionId}
            onChange={(e) => setDataConnectionId(e.target.value)}
            options={connections.map((c) => ({ value: c.id, label: `${c.name} (${c.provider})` }))}
          />
          <div className="grid grid-cols-2 gap-3">
            <Input
              label="Alias (ใช้ในแม่แบบ เช่น {{ ds.invoice }})"
              value={alias}
              disabled={Boolean(editing)}
              onChange={(e) => setAlias(e.target.value)}
              error={errors.alias}
            />
            <Input
              label="ชื่อเรียก"
              value={name}
              onChange={(e) => setName(e.target.value)}
              error={errors.name}
            />
          </div>
          <Input
            label="Cache TTL (Seconds, 0 = ไม่แคช)"
            type="number"
            value={cacheTtlSeconds}
            onChange={(e) => setCacheTtlSeconds(e.target.value)}
            error={errors.cacheTtlSeconds}
          />
          <div className="space-y-1">
            <label
              htmlFor="dataset-sql-query"
              className="block text-xs font-medium text-textSecondary"
            >
              Parameterized SQL Query (SELECT / WITH เท่านั้น)
            </label>
            <textarea
              id="dataset-sql-query"
              rows={4}
              value={sqlQueryTemplate}
              onChange={(e) => setSqlQueryTemplate(e.target.value)}
              className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
            />
            {errors.sqlQueryTemplate && (
              <p className="text-[11px] text-red-600">{errors.sqlQueryTemplate}</p>
            )}
          </div>
          <div className="space-y-1">
            <label
              htmlFor="dataset-param-schema"
              className="block text-xs font-medium text-textSecondary"
            >
              Parameter JSON Schema (ไม่บังคับ)
            </label>
            <textarea
              id="dataset-param-schema"
              rows={3}
              value={parameterSchema}
              onChange={(e) => setParameterSchema(e.target.value)}
              className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
            />
          </div>
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(deleteTarget)}
        onClose={() => setDeleteTarget(null)}
        onConfirm={async () => {
          if (!deleteTarget) return;
          try {
            await deleteDataset.mutateAsync(deleteTarget.id);
            toast('ลบ Dataset สำเร็จ', 'success');
            setDeleteTarget(null);
          } catch (err) {
            toast(extractErrorMessage(err, 'ลบ Dataset ไม่สำเร็จ'), 'error');
          }
        }}
        title="ยืนยันการลบ Dataset"
        message={`ต้องการลบ Dataset "${deleteTarget?.name ?? ''}" ใช่หรือไม่?`}
        confirmLabel="ลบ"
        variant="danger"
      />
    </div>
  );
}
