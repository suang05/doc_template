'use client';

import { Pencil, PlugZap, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { extractErrorMessage } from '@/lib/api/client';
import type { ConnectivityCheckDto, DataConnectionDto } from '@/lib/api/types';
import { useDataConnectionMutations, useDataConnections } from '../hooks/useDataConnections';
import { ConnectionFormModal } from './ConnectionFormModal';

export function ConnectionsSection() {
  const { toast } = useToast();
  const listQuery = useDataConnections();
  const { testConnection, deleteConnection } = useDataConnectionMutations();

  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<DataConnectionDto | null>(null);
  const [probeResult, setProbeResult] = useState<{
    name: string;
    result: ConnectivityCheckDto;
  } | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<DataConnectionDto | null>(null);

  const handleTest = async (item: DataConnectionDto) => {
    try {
      const res = await testConnection.mutateAsync(item.id);
      setProbeResult({ name: item.name, result: res.data });
    } catch (err) {
      toast(extractErrorMessage(err, 'ทดสอบการเชื่อมต่อไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<DataConnectionDto>[] = [
    {
      header: 'ชื่อการเชื่อมต่อ',
      accessor: (c) => (
        <div>
          <p className="font-semibold text-textPrimary">{c.name}</p>
          <p className="text-[10px] font-mono text-textMuted">v{c.version}</p>
        </div>
      ),
    },
    { header: 'Provider', accessor: (c) => <Badge variant="neutral">{c.provider}</Badge> },
    {
      header: 'สถานะ',
      accessor: (c) => (
        <Badge variant={c.isActive ? 'success' : 'error'}>
          {c.isActive ? 'Active' : 'Inactive'}
        </Badge>
      ),
    },
    {
      header: 'Credentials',
      accessor: (c) => (
        <span className="text-[11px] font-mono text-textMuted">
          {c.hasCredentialsConfigured ? 'Encrypted (AES-GCM)' : 'Not configured'}
        </span>
      ),
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (c) => (
        <div className="inline-flex items-center gap-1">
          <Button
            size="sm"
            variant="outline"
            icon={PlugZap}
            loading={testConnection.isPending && testConnection.variables === c.id}
            onClick={() => void handleTest(c)}
          >
            ทดสอบ
          </Button>
          <Button
            size="sm"
            variant="ghost"
            icon={Pencil}
            onClick={() => {
              setEditing(c);
              setModalOpen(true);
            }}
          >
            แก้ไข
          </Button>
          <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleteTarget(c)}>
            ลบ
          </Button>
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-3">
      <div className="flex justify-end">
        <Button
          size="sm"
          icon={Plus}
          onClick={() => {
            setEditing(null);
            setModalOpen(true);
          }}
        >
          เพิ่ม Data Connection
        </Button>
      </div>

      {probeResult && (
        <div
          className={`p-3 rounded-sm border text-xs flex items-center justify-between ${
            probeResult.result.reachable
              ? 'bg-emerald-50 border-emerald-200 text-emerald-900'
              : 'bg-red-50 border-red-200 text-red-900'
          }`}
        >
          <div>
            <p className="font-semibold">
              ผลทดสอบ &ldquo;{probeResult.name}&rdquo;:{' '}
              {probeResult.result.reachable ? 'เชื่อมต่อสำเร็จ' : 'เชื่อมต่อไม่ได้'} (
              {probeResult.result.latencyMs} ms)
            </p>
            <p className="text-[11px] font-mono mt-0.5">
              {probeResult.result.serverVersion
                ? `Server: ${probeResult.result.serverVersion} · `
                : ''}
              Read-Only Verified: {probeResult.result.readOnlyVerified ? 'Yes' : 'No'}
              {probeResult.result.message ? ` · ${probeResult.result.message}` : ''}
            </p>
          </div>
          <Button size="sm" variant="ghost" onClick={() => setProbeResult(null)}>
            ปิด
          </Button>
        </div>
      )}

      <Table
        columns={columns}
        data={listQuery.data?.data ?? []}
        keyExtractor={(c) => c.id}
        loading={listQuery.isLoading}
        emptyMessage="ยังไม่มี Data Connection ในองค์กรนี้"
      />

      <ConnectionFormModal
        isOpen={modalOpen}
        editing={editing}
        onClose={() => setModalOpen(false)}
        onConflictReload={() => void listQuery.refetch()}
      />

      <ConfirmModal
        isOpen={Boolean(deleteTarget)}
        onClose={() => setDeleteTarget(null)}
        onConfirm={async () => {
          if (!deleteTarget) return;
          try {
            await deleteConnection.mutateAsync(deleteTarget.id);
            toast('ลบ Data Connection สำเร็จ', 'success');
            setDeleteTarget(null);
          } catch (err) {
            toast(extractErrorMessage(err, 'ลบ Data Connection ไม่สำเร็จ'), 'error');
          }
        }}
        title="ยืนยันการลบ Data Connection"
        message={`ต้องการลบ "${deleteTarget?.name ?? ''}" ใช่หรือไม่?`}
        confirmLabel="ลบ"
        variant="danger"
      />
    </div>
  );
}
