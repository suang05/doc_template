'use client';

import { ChevronRight, History, RotateCcw } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Input } from '@/components/ui/Input';
import { PageHeader } from '@/components/ui/PageHeader';
import { type Column, Table } from '@/components/ui/Table';
import type { AuditLogDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { useManagementAuditLogs } from '../hooks/useManagement';

export function ManagementAuditLogsView() {
  const [tenantIdFilter, setTenantIdFilter] = useState('');
  const [localActionFilter, setLocalActionFilter] = useState('');
  const [cursor, setCursor] = useState<string | undefined>(undefined);

  const logsQuery = useManagementAuditLogs({
    tenantId: tenantIdFilter.trim() || undefined,
    cursor,
    limit: 50,
  });

  const rawItems = logsQuery.data?.data ?? [];
  const filteredItems = localActionFilter.trim()
    ? rawItems.filter((item) =>
        item.action.toLowerCase().includes(localActionFilter.trim().toLowerCase()),
      )
    : rawItems;

  const columns: Column<AuditLogDto>[] = [
    {
      header: 'เวลา (UTC/Local)',
      accessor: (row) => (
        <span className="font-mono text-[11px]">{formatDateTime(row.createdAt)}</span>
      ),
    },
    {
      header: 'ผู้ดำเนินการ',
      accessor: (row) => (
        <div>
          <p className="font-medium text-textPrimary">{row.callerIdentity}</p>
          <p className="text-[10px] font-mono text-textMuted">{row.actorType}</p>
        </div>
      ),
    },
    {
      header: 'Action',
      accessor: (row) => <Badge variant="neutral">{row.action}</Badge>,
    },
    {
      header: 'Resource',
      accessor: (row) => (
        <span className="font-mono text-[11px]">
          {row.resourceType}:{row.resourceId}
        </span>
      ),
    },
    {
      header: 'Tenant / Trace',
      accessor: (row) => (
        <div className="font-mono text-[10px] text-textMuted">
          <p>{row.tenantId ?? 'global'}</p>
          {row.traceId && <p className="truncate max-w-[160px]">{row.traceId}</p>}
        </div>
      ),
    },
  ];

  const meta = logsQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="Global Audit Logs"
        description="บันทึกเหตุการณ์ระดับแพลตฟอร์มและการเข้าใช้งาน Support Mode (SuperAdmin)"
        icon={History}
      />

      <div className="flex flex-wrap items-end gap-2">
        <div className="w-72">
          <Input
            label="กรองตาม Tenant ID (Server)"
            placeholder="UUID ขององค์กร..."
            value={tenantIdFilter}
            onChange={(e) => {
              setTenantIdFilter(e.target.value);
              setCursor(undefined);
            }}
          />
        </div>
        <div className="w-60">
          <Input
            label="กรอง Action (หน้าปัจจุบัน)"
            placeholder="เช่น TenantSuspended..."
            value={localActionFilter}
            onChange={(e) => setLocalActionFilter(e.target.value)}
          />
        </div>
        {cursor && (
          <Button size="sm" variant="outline" icon={RotateCcw} onClick={() => setCursor(undefined)}>
            กลับหน้าแรก
          </Button>
        )}
      </div>

      <Table
        columns={columns}
        data={filteredItems}
        keyExtractor={(row) => row.id}
        loading={logsQuery.isLoading}
        emptyMessage="ไม่พบข้อมูล Audit Logs"
      />

      {meta?.hasMore && meta.nextCursor && (
        <div className="flex justify-end">
          <Button
            size="sm"
            variant="outline"
            icon={ChevronRight}
            onClick={() => setCursor(meta.nextCursor ?? undefined)}
          >
            โหลดหน้าถัดไป
          </Button>
        </div>
      )}
    </div>
  );
}
