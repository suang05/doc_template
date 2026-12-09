'use client';

import { Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { Select } from '@/components/ui/Select';
import { useToast } from '@/components/ui/Toast';
import { type OutputFormat, outputFormats } from '@/constants/domain';
import { useIdempotencyKey } from '@/hooks/useIdempotencyKey';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import { mapArrayFieldErrors } from '@/lib/api/problemDetails';
import type { EnqueueDocumentJobItemRequest, TemplateSummaryDto } from '@/lib/api/types';
import { useDocumentJobMutations } from '../hooks/useDocumentJobs';

interface BatchRow {
  id: string;
  documentRef: string;
  variablesJson: string;
}

interface BatchEnqueueModalProps {
  isOpen: boolean;
  onClose: () => void;
  templates: TemplateSummaryDto[];
  onEnqueued: (jobId: string) => void;
}

function parseBatchRows(
  rows: BatchRow[],
):
  | { ok: true; items: EnqueueDocumentJobItemRequest[] }
  | { ok: false; rowErrors: Record<number, Record<string, string>> } {
  const items: EnqueueDocumentJobItemRequest[] = [];
  for (let i = 0; i < rows.length; i += 1) {
    const row = rows[i];
    if (!row) continue;
    if (!row.documentRef.trim()) {
      return { ok: false, rowErrors: { [i]: { documentRef: 'กรุณาระบุ Document Ref' } } };
    }
    try {
      const parsedVars = row.variablesJson.trim()
        ? (JSON.parse(row.variablesJson) as Record<string, unknown>)
        : {};
      items.push({ documentRef: row.documentRef.trim(), variables: parsedVars });
    } catch {
      return { ok: false, rowErrors: { [i]: { variables: 'JSON ตัวแปรไม่ถูกต้อง' } } };
    }
  }
  return { ok: true, items };
}

export function BatchEnqueueModal({
  isOpen,
  onClose,
  templates,
  onEnqueued,
}: BatchEnqueueModalProps) {
  const { toast } = useToast();
  const { enqueueJob } = useDocumentJobMutations();
  const idempotency = useIdempotencyKey();

  const publishedTemplates = templates.filter((t) => t.publishedVersionNumber !== null);
  const [templateSlug, setTemplateSlug] = useState(publishedTemplates[0]?.slug ?? '');
  const [outputFormat, setOutputFormat] = useState<OutputFormat>('Pdf');
  const [bundleAsZip, setBundleAsZip] = useState(true);
  const [rows, setRows] = useState<BatchRow[]>([
    { id: 'row-1', documentRef: 'BATCH-001', variablesJson: '{}' },
  ]);
  const [rowErrors, setRowErrors] = useState<Record<number, Record<string, string>>>({});
  const [generalError, setGeneralError] = useState<string | null>(null);

  const addRow = () => {
    setRows((prev) => [
      ...prev,
      {
        id: `row-${Date.now()}-${prev.length + 1}`,
        documentRef: `BATCH-${String(prev.length + 1).padStart(3, '0')}`,
        variablesJson: '{}',
      },
    ]);
  };

  const updateRow = (index: number, patch: Partial<BatchRow>) => {
    setRows((prev) => prev.map((r, idx) => (idx === index ? { ...r, ...patch } : r)));
  };

  const removeRow = (index: number) => {
    setRows((prev) => (prev.length > 1 ? prev.filter((_, idx) => idx !== index) : prev));
  };

  const handleSubmitError = (err: unknown) => {
    if (err instanceof ApiError) {
      const mappedRows = mapArrayFieldErrors(err.fieldErrors, 'items');
      if (Object.keys(mappedRows).length > 0) setRowErrors(mappedRows);
      setGeneralError(err.detail ?? err.message);
      return;
    }
    setGeneralError(extractErrorMessage(err, 'ส่งงานไม่สำเร็จ'));
  };

  const handleSubmit = async () => {
    setRowErrors({});
    setGeneralError(null);
    const slugToUse = templateSlug || publishedTemplates[0]?.slug || '';
    if (!slugToUse) {
      setGeneralError('กรุณาเลือกแม่แบบที่เผยแพร่ (Published) แล้ว');
      return;
    }

    const parsedRows = parseBatchRows(rows);
    if (!parsedRows.ok) {
      setRowErrors(parsedRows.rowErrors);
      return;
    }

    try {
      const res = await enqueueJob.mutateAsync({
        body: { templateSlug: slugToUse, outputFormat, bundleAsZip, items: parsedRows.items },
        idempotencyKey: idempotency.getKey(),
      });
      idempotency.resetKey();
      toast('ส่งงานแบบกลุ่มเข้าสู่คิวแล้ว', 'success');
      onClose();
      onEnqueued(res.data.id);
    } catch (err) {
      handleSubmitError(err);
    }
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title="สร้างงานผลิตเอกสารแบบกลุ่ม (Enqueue Batch Job)"
      maxWidth="2xl"
      footer={
        <>
          <Button variant="ghost" size="sm" onClick={onClose}>
            ยกเลิก
          </Button>
          <Button size="sm" loading={enqueueJob.isPending} onClick={() => void handleSubmit()}>
            ส่งเข้าคิว ({rows.length} รายการ)
          </Button>
        </>
      }
    >
      <div className="space-y-3">
        {generalError && (
          <div className="p-2.5 rounded-sm bg-red-50 border border-red-200 text-xs text-red-700">
            {generalError}
          </div>
        )}

        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <Select
            label="แม่แบบ (Published)"
            value={templateSlug || publishedTemplates[0]?.slug || ''}
            onChange={(e) => setTemplateSlug(e.target.value)}
            options={publishedTemplates.map((t) => ({
              value: t.slug,
              label: `${t.name} (${t.slug} v${t.publishedVersionNumber})`,
            }))}
          />
          <Select
            label="รูปแบบผลลัพธ์"
            value={outputFormat}
            onChange={(e) => setOutputFormat(e.target.value as OutputFormat)}
            options={outputFormats.map((f) => ({ value: f, label: f }))}
          />
        </div>

        <label className="flex items-center gap-1.5 text-xs text-textPrimary cursor-pointer">
          <input
            type="checkbox"
            checked={bundleAsZip}
            onChange={(e) => setBundleAsZip(e.target.checked)}
          />
          รวมไฟล์ผลลัพธ์เป็น ZIP Archive พร้อม `manifest.json`
        </label>

        <div className="space-y-2">
          <div className="flex items-center justify-between">
            <span className="text-xs font-semibold text-textPrimary">รายการเอกสาร (1–500)</span>
            <Button size="sm" variant="outline" icon={Plus} onClick={addRow}>
              เพิ่มแถว
            </Button>
          </div>

          <div className="space-y-2 max-h-64 overflow-y-auto pr-1">
            {rows.map((row, idx) => {
              const err = rowErrors[idx];
              return (
                <div
                  key={row.id}
                  className="grid grid-cols-12 gap-2 items-start p-2 border border-border rounded-sm bg-surfaceSubtle/40"
                >
                  <div className="col-span-4">
                    <Input
                      placeholder="Document Ref"
                      value={row.documentRef}
                      onChange={(e) => updateRow(idx, { documentRef: e.target.value })}
                      error={err?.documentRef}
                    />
                  </div>
                  <div className="col-span-7">
                    <Input
                      placeholder='{"customerName":"สมชาย"}'
                      value={row.variablesJson}
                      onChange={(e) => updateRow(idx, { variablesJson: e.target.value })}
                      error={err?.variables ?? err?._row}
                    />
                  </div>
                  <div className="col-span-1 flex justify-end pt-1">
                    <button
                      type="button"
                      onClick={() => removeRow(idx)}
                      disabled={rows.length <= 1}
                      aria-label="ลบแถว"
                      className="p-1 text-textMuted hover:text-red-600 disabled:opacity-30 cursor-pointer"
                    >
                      <Trash2 className="w-3.5 h-3.5" />
                    </button>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </Modal>
  );
}
