'use client';

import { Ban, Download, RotateCw } from 'lucide-react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { ACTIVE_JOB_STATUSES } from '@/constants/domain';
import { extractErrorMessage } from '@/lib/api/client';
import type { DocumentJobItemDto } from '@/lib/api/types';
import { downloadBlobFile } from '@/utils/download';
import { jobsApi } from '../api/jobs.api';
import { useDocumentJobDetail, useDocumentJobMutations } from '../hooks/useDocumentJobs';

interface JobDetailModalProps {
  jobId: string | null;
  onClose: () => void;
}

export function JobDetailModal({ jobId, onClose }: JobDetailModalProps) {
  const { toast } = useToast();
  const detailQuery = useDocumentJobDetail(jobId);
  const { cancelJob, retryJob } = useDocumentJobMutations();

  const job = detailQuery.data?.data;
  const isActive = Boolean(job && ACTIVE_JOB_STATUSES.has(job.status));
  const canRetry = Boolean(job && (job.status === 'Failed' || job.status === 'PartiallySucceeded'));

  const handleDownloadArchive = async () => {
    if (!job) return;
    try {
      const res = await jobsApi.downloadArchive(job.id);
      downloadBlobFile(res.blob, res.fileName ?? `batch-${job.id}.zip`);
    } catch (err) {
      toast(extractErrorMessage(err, 'ดาวน์โหลดไฟล์ ZIP ไม่สำเร็จ'), 'error');
    }
  };

  const itemColumns: Column<DocumentJobItemDto>[] = [
    { header: '#', accessor: (i) => <span className="font-mono">{i.itemIndex}</span> },
    { header: 'Document Ref', accessor: (i) => <span className="font-mono">{i.documentRef}</span> },
    {
      header: 'สถานะ',
      accessor: (i) => (
        <Badge
          variant={
            i.status === 'Succeeded' ? 'success' : i.status === 'Failed' ? 'error' : 'warning'
          }
        >
          {i.status}
        </Badge>
      ),
    },
    {
      header: 'เวลา (ms)',
      align: 'right',
      accessor: (i) => <span className="font-mono text-[11px]">{i.renderDurationMs}</span>,
    },
    {
      header: 'ข้อผิดพลาด',
      accessor: (i) =>
        i.errorCode ? (
          <span className="text-[11px] font-mono text-red-600">
            {i.errorCode}: {i.errorDetail ?? ''}
          </span>
        ) : (
          <span className="text-textMuted">-</span>
        ),
    },
  ];

  return (
    <Modal
      isOpen={Boolean(jobId)}
      onClose={onClose}
      title={`รายละเอียด Batch Job: ${job?.id.slice(0, 8) ?? ''}`}
      maxWidth="4xl"
      footer={
        <>
          {isActive && job && (
            <Button
              size="sm"
              variant="outline"
              icon={Ban}
              loading={cancelJob.isPending}
              onClick={async () => {
                try {
                  await cancelJob.mutateAsync(job.id);
                  toast('ส่งคำขอยกเลิกงานแล้ว', 'success');
                } catch (err) {
                  toast(extractErrorMessage(err, 'ยกเลิกไม่สำเร็จ'), 'error');
                }
              }}
            >
              ยกเลิกงาน
            </Button>
          )}
          {canRetry && job && (
            <Button
              size="sm"
              variant="outline"
              icon={RotateCw}
              loading={retryJob.isPending}
              onClick={async () => {
                try {
                  await retryJob.mutateAsync(job.id);
                  toast('ส่งรายการที่ล้มเหลวกลับเข้าคิวแล้ว', 'success');
                } catch (err) {
                  toast(extractErrorMessage(err, 'สั่งทำงานซ้ำไม่สำเร็จ'), 'error');
                }
              }}
            >
              ลองใหม่ (Failed Items)
            </Button>
          )}
          {job?.hasArchive && (
            <Button size="sm" icon={Download} onClick={() => void handleDownloadArchive()}>
              ดาวน์โหลด ZIP Archive
            </Button>
          )}
          <Button size="sm" variant="ghost" onClick={onClose}>
            ปิด
          </Button>
        </>
      }
    >
      {job ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center gap-3 text-xs bg-surfaceSubtle p-2.5 rounded-sm border border-border">
            <Badge
              variant={
                job.status === 'Succeeded'
                  ? 'success'
                  : job.status === 'Failed'
                    ? 'error'
                    : 'warning'
              }
            >
              {job.status}
            </Badge>
            <span>
              สำเร็จ <strong>{job.succeededCount}</strong> / {job.totalCount} (ล้มเหลว{' '}
              <strong className="text-red-600">{job.failedCount}</strong>)
            </span>
            <span className="font-mono text-[11px] text-textMuted">
              รูปแบบ: {job.outputFormat} · v{job.templateVersionNumber} · Attempt #{job.attemptCount}
            </span>
            {isActive && (
              <span className="ml-auto text-[11px] text-primary font-mono">
                Polling อัตโนมัติทุก 2 วินาที...
              </span>
            )}
          </div>

          <Table
            columns={itemColumns}
            data={job.items ?? []}
            keyExtractor={(i) => i.id}
            emptyMessage="ยังไม่มีรายการย่อย"
          />
        </div>
      ) : (
        <p className="text-xs text-textMuted">กำลังโหลดรายละเอียดงาน...</p>
      )}
    </Modal>
  );
}
