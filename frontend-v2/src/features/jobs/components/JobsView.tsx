'use client';

import { ChevronRight, Eye, ListChecks, Plus, RotateCcw } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { PageHeader } from '@/components/ui/PageHeader';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { documentJobStatuses } from '@/constants/domain';
import { useTemplates } from '@/features/templates';
import type { DocumentJobSummaryDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { useDocumentJobs } from '../hooks/useDocumentJobs';
import { BatchEnqueueModal } from './BatchEnqueueModal';
import { JobDetailModal } from './JobDetailModal';

function statusBadgeVariant(status: string): 'success' | 'error' | 'warning' | 'neutral' {
  if (status === 'Succeeded') return 'success';
  if (status === 'Failed' || status === 'Canceled') return 'error';
  if (status === 'PartiallySucceeded' || status === 'Running' || status === 'Queued') {
    return 'warning';
  }
  return 'neutral';
}

export function JobsView() {
  const [statusFilter, setStatusFilter] = useState('');
  const [cursor, setCursor] = useState<string | undefined>(undefined);
  const [enqueueOpen, setEnqueueOpen] = useState(false);
  const [selectedJobId, setSelectedJobId] = useState<string | null>(null);

  const jobsQuery = useDocumentJobs({ status: statusFilter || undefined, cursor, limit: 30 });
  const templatesQuery = useTemplates({ page: 1, pageSize: 100 });

  const columns: Column<DocumentJobSummaryDto>[] = [
    {
      header: 'Job ID / เวลา',
      accessor: (j) => (
        <div>
          <p className="font-mono text-xs text-textPrimary">{j.id.slice(0, 12)}…</p>
          <p className="text-[10px] font-mono text-textMuted">{formatDateTime(j.createdAt)}</p>
        </div>
      ),
    },
    {
      header: 'สถานะ',
      accessor: (j) => <Badge variant={statusBadgeVariant(j.status)}>{j.status}</Badge>,
    },
    {
      header: 'ความคืบหน้า',
      accessor: (j) => (
        <span className="font-mono text-xs">
          {j.succeededCount}/{j.totalCount}
          {j.failedCount > 0 ? (
            <span className="text-red-600 ml-1">({j.failedCount} fail)</span>
          ) : null}
        </span>
      ),
    },
    {
      header: 'รูปแบบ',
      accessor: (j) => (
        <span className="font-mono text-xs">
          {j.outputFormat} · v{j.templateVersionNumber}
        </span>
      ),
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (j) => (
        <Button size="sm" variant="outline" icon={Eye} onClick={() => setSelectedJobId(j.id)}>
          รายละเอียด
        </Button>
      ),
    },
  ];

  const meta = jobsQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="งานผลิตเอกสารแบบกลุ่ม (Batch Jobs)"
        description="Pipeline C — ติดตามความคืบหน้าแบบ 2s Polling (เฉพาะงานที่กำลังรัน), ลองใหม่เฉพาะรายการที่พัง และดาวน์โหลด ZIP Archive"
        icon={ListChecks}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setEnqueueOpen(true)}>
            สร้าง Batch Job
          </Button>
        }
      />

      <div className="flex items-end gap-2">
        <div className="w-48">
          <Select
            label="กรองตามสถานะ"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setCursor(undefined);
            }}
            options={[
              { value: '', label: 'ทั้งหมด' },
              ...documentJobStatuses.map((s) => ({ value: s, label: s })),
            ]}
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
        data={jobsQuery.data?.data ?? []}
        keyExtractor={(j) => j.id}
        loading={jobsQuery.isLoading}
        emptyMessage="ยังไม่มีงานผลิตเอกสารแบบกลุ่ม"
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

      <BatchEnqueueModal
        isOpen={enqueueOpen}
        onClose={() => setEnqueueOpen(false)}
        templates={templatesQuery.data?.data ?? []}
        onEnqueued={(id) => setSelectedJobId(id)}
      />

      <JobDetailModal jobId={selectedJobId} onClose={() => setSelectedJobId(null)} />
    </div>
  );
}
