'use client';

import { ChevronRight, History, RotateCcw } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { PageHeader } from '@/components/ui/PageHeader';
import { type Column, Table } from '@/components/ui/Table';
import type { AuditLogDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { useTenantAuditLogs } from '../hooks/useGenerationLogs';

export function AuditView() {
  const [cursor, setCursor] = useState<string | undefined>(undefined);
  const auditQuery = useTenantAuditLogs({ cursor, limit: 50 });

  const columns: Column<AuditLogDto>[] = [
    {
      header: 'เวลา',
      accessor: (r) => <span className="font-mono text-[11px]">{formatDateTime(r.createdAt)}</span>,
    },
    {
      header: 'ผู้ดำเนินการ',
      accessor: (r) => (
        <div>
          <p className="font-medium text-textPrimary">{r.callerIdentity}</p>
          <p className="text-[10px] font-mono text-textMuted">{r.actorType}</p>
        </div>
      ),
    },
    {
      header: 'Action',
      accessor: (r) => <Badge variant="neutral">{r.action}</Badge>,
    },
    {
      header: 'Resource',
      accessor: (r) => (
        <span className="font-mono text-[11px]">
          {r.resourceType}:{r.resourceId}
        </span>
      ),
    },
    {
      header: 'Trace ID',
      accessor: (r) => (
        <span className="font-mono text-[10px] text-textMuted">{r.traceId ?? '-'}</span>
      ),
    },
  ];

  const meta = auditQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="Tenant Audit Logs"
        description="บันทึกการเปลี่ยนแปลงและการเข้าถึงข้อมูลสำคัญภายในองค์กรนี้"
        icon={History}
        actions={
          cursor ? (
            <Button
              size="sm"
              variant="outline"
              icon={RotateCcw}
              onClick={() => setCursor(undefined)}
            >
              กลับหน้าแรก
            </Button>
          ) : undefined
        }
      />

      <Table
        columns={columns}
        data={auditQuery.data?.data ?? []}
        keyExtractor={(r) => r.id}
        loading={auditQuery.isLoading}
        emptyMessage="ยังไม่มีบันทึก Audit Log"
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
