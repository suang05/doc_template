'use client';

import { ChevronRight, Eye, ListOrdered, RotateCcw } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { CodeBlock } from '@/components/ui/CodeBlock';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { isSuccessGenerationStatus } from '@/constants/domain';
import { extractErrorMessage } from '@/lib/api/client';
import type { GenerationLogSummaryDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { useGenerationLogPayload, useGenerationLogs } from '../hooks/useGenerationLogs';

export function LogsView() {
  const [templateSlug, setTemplateSlug] = useState('');
  const [status, setStatus] = useState('');
  const [cursor, setCursor] = useState<string | undefined>(undefined);
  const [inspectLogId, setInspectLogId] = useState<string | null>(null);

  const logsQuery = useGenerationLogs({
    templateSlug: templateSlug.trim() || undefined,
    status: status || undefined,
    cursor,
    limit: 50,
  });

  const payloadQuery = useGenerationLogPayload(inspectLogId);

  const columns: Column<GenerationLogSummaryDto>[] = [
    {
      header: 'เวลา',
      accessor: (r) => <span className="font-mono text-[11px]">{formatDateTime(r.createdAt)}</span>,
    },
    {
      header: 'แม่แบบ / รุ่น',
      accessor: (r) => (
        <span className="font-mono text-xs text-textPrimary">
          {r.templateSlug} <span className="text-textMuted">v{r.templateVersionNumber}</span>
        </span>
      ),
    },
    {
      header: 'Pipeline / รูปแบบ',
      accessor: (r) => (
        <div className="flex items-center gap-1.5">
          <Badge variant="neutral">{r.pipeline}</Badge>
          <span className="font-mono text-[11px]">{r.outputFormat}</span>
        </div>
      ),
    },
    {
      header: 'สถานะ',
      accessor: (r) => (
        <div className="space-y-0.5">
          <Badge variant={isSuccessGenerationStatus(r.status) ? 'success' : 'error'}>
            {r.status}
          </Badge>
          {r.errorCode && <p className="text-[10px] font-mono text-red-600">{r.errorCode}</p>}
        </div>
      ),
    },
    {
      header: 'ระยะเวลา',
      align: 'right',
      accessor: (r) => <span className="font-mono text-[11px]">{r.renderDurationMs} ms</span>,
    },
    {
      header: 'Payload',
      align: 'right',
      accessor: (r) => (
        <Button size="sm" variant="ghost" icon={Eye} onClick={() => setInspectLogId(r.id)}>
          ดู Payload
        </Button>
      ),
    },
  ];

  const meta = logsQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="ประวัติการสร้างเอกสาร (Generation Logs)"
        description="ตรวจสอบประวัติการเรนเดอร์ทุก Pipeline พร้อมดู Input Payload แบบ Audited (Tenant Admin)"
        icon={ListOrdered}
      />

      <div className="flex flex-wrap items-end gap-2">
        <div className="w-60">
          <Input
            label="Template Slug"
            placeholder="เช่น invoice-standard"
            value={templateSlug}
            onChange={(e) => {
              setTemplateSlug(e.target.value);
              setCursor(undefined);
            }}
          />
        </div>
        <div className="w-44">
          <Select
            label="สถานะ"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value);
              setCursor(undefined);
            }}
            options={[
              { value: '', label: 'ทั้งหมด' },
              { value: 'Succeeded', label: 'Succeeded' },
              { value: 'Failed', label: 'Failed' },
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
        data={logsQuery.data?.data ?? []}
        keyExtractor={(r) => r.id}
        loading={logsQuery.isLoading}
        emptyMessage="ยังไม่มีประวัติการสร้างเอกสาร"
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

      <Modal
        isOpen={Boolean(inspectLogId)}
        onClose={() => setInspectLogId(null)}
        title="Generation Input Payload"
        maxWidth="2xl"
      >
        {payloadQuery.isLoading ? (
          <p className="text-xs text-textMuted">กำลังโหลด Payload...</p>
        ) : payloadQuery.isError ? (
          <p className="text-xs text-red-600">
            {extractErrorMessage(
              payloadQuery.error,
              'ไม่สามารถอ่าน Payload ได้ (ต้องใช้สิทธิ์ Tenant Admin)',
            )}
          </p>
        ) : payloadQuery.data?.data ? (
          <div className="space-y-2">
            <p className="text-[11px] font-mono text-textMuted">
              SHA-256: {payloadQuery.data.data.payloadSha256Hex} ·{' '}
              {payloadQuery.data.data.payloadSizeBytes} bytes
            </p>
            <CodeBlock code={payloadQuery.data.data.payloadJson} language="json" />
          </div>
        ) : null}
      </Modal>
    </div>
  );
}
