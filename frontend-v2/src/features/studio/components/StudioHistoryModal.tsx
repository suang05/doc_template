'use client';

import { CheckCircle2, RotateCcw, Upload } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { type Column, Table } from '@/components/ui/Table';
import type { TemplateDto, TemplateVersionDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';

interface StudioHistoryModalProps {
  isOpen: boolean;
  onClose: () => void;
  template: TemplateDto;
  isBusy: boolean;
  onPublish: (versionNumber: number) => Promise<void>;
  onRollback: (targetVersionNumber: number) => Promise<void>;
  onUploadDraftVersion: (file: File) => Promise<void>;
}

export function StudioHistoryModal({
  isOpen,
  onClose,
  template,
  isBusy,
  onPublish,
  onRollback,
  onUploadDraftVersion,
}: StudioHistoryModalProps) {
  const [selectedFile, setSelectedFile] = useState<File | null>(null);

  const columns: Column<TemplateVersionDto>[] = [
    {
      header: 'รุ่น (Version)',
      accessor: (v) => (
        <span className="font-mono font-semibold text-textPrimary">v{v.versionNumber}</span>
      ),
    },
    { header: 'รูปแบบ', accessor: (v) => <Badge variant="neutral">{v.format}</Badge> },
    {
      header: 'สถานะ',
      accessor: (v) => (
        <Badge
          variant={
            v.status === 'Published' ? 'success' : v.status === 'Draft' ? 'warning' : 'neutral'
          }
        >
          {v.status}
        </Badge>
      ),
    },
    {
      header: 'สร้างเมื่อ',
      accessor: (v) => <span className="font-mono text-[11px]">{formatDateTime(v.createdAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (v) => (
        <div className="inline-flex items-center gap-1">
          {v.status === 'Draft' && (
            <Button
              size="sm"
              variant="outline"
              icon={CheckCircle2}
              disabled={isBusy}
              onClick={() => void onPublish(v.versionNumber)}
            >
              Publish
            </Button>
          )}
          {v.status === 'Archived' && (
            <Button
              size="sm"
              variant="ghost"
              icon={RotateCcw}
              disabled={isBusy}
              onClick={() => void onRollback(v.versionNumber)}
            >
              Rollback
            </Button>
          )}
        </div>
      ),
    },
  ];

  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title={`ประวัติรุ่นของแม่แบบ: ${template.slug} (ETag v${template.version})`}
      maxWidth="2xl"
      footer={
        <Button size="sm" variant="ghost" onClick={onClose}>
          ปิด
        </Button>
      }
    >
      <div className="space-y-4">
        <div className="p-3 border border-border rounded-sm bg-surfaceSubtle/50 flex flex-wrap items-center justify-between gap-2">
          <input
            type="file"
            accept=".html,.htm,.docx,.xlsx"
            onChange={(e) => setSelectedFile(e.target.files?.[0] ?? null)}
            className="text-xs text-textSecondary"
          />
          <Button
            size="sm"
            variant="outline"
            icon={Upload}
            disabled={!selectedFile || isBusy}
            onClick={async () => {
              if (!selectedFile) return;
              await onUploadDraftVersion(selectedFile);
              setSelectedFile(null);
            }}
          >
            อัปโหลดรุ่น Draft ใหม่
          </Button>
        </div>

        <Table
          columns={columns}
          data={[...template.versions].sort((a, b) => b.versionNumber - a.versionNumber)}
          keyExtractor={(v) => v.id}
          emptyMessage="ยังไม่มีประวัติรุ่น"
        />
      </div>
    </Modal>
  );
}
