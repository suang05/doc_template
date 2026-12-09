'use client';

import { FileText, Play } from 'lucide-react';
import { useCallback, useMemo, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { CardBlock } from '@/components/ui/CardBlock';
import { Input } from '@/components/ui/Input';
import { PageHeader } from '@/components/ui/PageHeader';
import { PdfPreviewPanel } from '@/components/ui/PdfPreviewPanel';
import { Select } from '@/components/ui/Select';
import { useToast } from '@/components/ui/Toast';
import { type OutputFormat, outputFormats } from '@/constants/domain';
import { useTemplates } from '@/features/templates';
import { useIdempotencyKey } from '@/hooks/useIdempotencyKey';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { GenerateDocumentDto } from '@/lib/api/types';
import { documentsApi } from '../api/documents.api';
import { useDocumentGenerator } from '../hooks/useDocumentGenerator';
import { GeneratorResultCard } from './GeneratorResultCard';

export function GeneratorView() {
  const { toast } = useToast();
  const templatesQuery = useTemplates({ page: 1, pageSize: 100 });
  const { generateMutation, retryAfterRemaining } = useDocumentGenerator();
  const idempotency = useIdempotencyKey();

  const publishedTemplates = useMemo(
    () => (templatesQuery.data?.data ?? []).filter((t) => t.publishedVersionNumber !== null),
    [templatesQuery.data],
  );

  const [selectedSlug, setSelectedSlug] = useState('');
  const [documentRef, setDocumentRef] = useState('DOC-2026-0001');
  const [outputFormat, setOutputFormat] = useState<OutputFormat>('Pdf');
  const [allowRevision, setAllowRevision] = useState(false);
  const [variablesJson, setVariablesJson] = useState(
    '{\n  "customerName": "บริษัท สัมมากร จำกัด (มหาชน)"\n}',
  );
  const [datasetParamsJson, setDatasetParamsJson] = useState('{}');
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [generated, setGenerated] = useState<GenerateDocumentDto | null>(null);

  const effectiveSlug = selectedSlug || publishedTemplates[0]?.slug || '';

  const previewPayloadKey = useMemo(
    () => JSON.stringify({ effectiveSlug, variablesJson, datasetParamsJson }),
    [effectiveSlug, variablesJson, datasetParamsJson],
  );

  const handlePreview = useCallback(
    async (_payloadKey: string, signal: AbortSignal): Promise<Blob> => {
      if (!effectiveSlug) {
        throw new Error('กรุณาเลือกแม่แบบที่เผยแพร่แล้วก่อนดูตัวอย่าง');
      }
      const variables = variablesJson.trim()
        ? (JSON.parse(variablesJson) as Record<string, unknown>)
        : {};
      const datasetParams = datasetParamsJson.trim()
        ? (JSON.parse(datasetParamsJson) as Record<string, Record<string, unknown>>)
        : undefined;

      const res = await documentsApi.preview(
        {
          templateSlug: effectiveSlug,
          outputFormat: 'Pdf',
          variables,
          datasetParams,
        },
        signal,
      );
      return res.blob;
    },
    [effectiveSlug, variablesJson, datasetParamsJson],
  );

  const handleGenerate = async () => {
    setFieldErrors({});
    if (!effectiveSlug) {
      toast('ไม่พบแม่แบบที่เผยแพร่แล้ว', 'error');
      return;
    }

    let variables: Record<string, unknown>;
    let datasetParams: Record<string, Record<string, unknown>> | undefined;
    try {
      variables = variablesJson.trim()
        ? (JSON.parse(variablesJson) as Record<string, unknown>)
        : {};
      datasetParams = datasetParamsJson.trim()
        ? (JSON.parse(datasetParamsJson) as Record<string, Record<string, unknown>>)
        : undefined;
    } catch {
      setFieldErrors({ variables: 'JSON ตัวแปรหรือพารามิเตอร์ไม่ถูกต้อง' });
      return;
    }

    try {
      const res = await generateMutation.mutateAsync({
        body: {
          templateSlug: effectiveSlug,
          documentRef: documentRef.trim(),
          outputFormat,
          allowRevision,
          variables,
          datasetParams,
        },
        idempotencyKey: idempotency.getKey(),
      });
      idempotency.resetKey();
      setGenerated(res.data);
      toast(`สร้างเอกสาร ${res.data.documentRef} v${res.data.versionNumber} สำเร็จ`, 'success');
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setFieldErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'สร้างเอกสารไม่สำเร็จ'), 'error');
    }
  };

  return (
    <div className="flex flex-col h-full gap-3 min-h-0">
      <PageHeader
        title="สร้างเอกสาร (Document Generator — Pipeline A & B)"
        description="ทดสอบ Live Preview แบบ Stateless และสร้างเอกสารจริงพร้อมบันทึก MinIO/Idempotency-Key"
        icon={FileText}
        actions={
          <Button
            size="sm"
            icon={Play}
            loading={generateMutation.isPending}
            disabled={!effectiveSlug || retryAfterRemaining > 0}
            onClick={() => void handleGenerate()}
          >
            {retryAfterRemaining > 0
              ? `รอ Rate Limit (${retryAfterRemaining}s)`
              : 'สร้างและบันทึกเอกสาร (Pipeline A)'}
          </Button>
        }
      />

      <div className="flex-1 grid grid-cols-1 lg:grid-cols-2 gap-3 min-h-0">
        <div className="overflow-y-auto space-y-3 pr-1">
          <CardBlock title="ตั้งค่าการสร้างเอกสาร">
            <div className="space-y-3">
              <Select
                label="แม่แบบที่เผยแพร่แล้ว (Published Template)"
                value={effectiveSlug}
                onChange={(e) => setSelectedSlug(e.target.value)}
                options={
                  publishedTemplates.length > 0
                    ? publishedTemplates.map((t) => ({
                        value: t.slug,
                        label: `${t.name} (${t.slug} v${t.publishedVersionNumber})`,
                      }))
                    : [{ value: '', label: '-- ยังไม่มีแม่แบบที่เผยแพร่ --' }]
                }
              />
              <div className="grid grid-cols-2 gap-3">
                <Input
                  label="Document Ref"
                  value={documentRef}
                  onChange={(e) => setDocumentRef(e.target.value)}
                  error={fieldErrors.documentRef}
                />
                <Select
                  label="รูปแบบไฟล์ (Output Format)"
                  value={outputFormat}
                  onChange={(e) => setOutputFormat(e.target.value as OutputFormat)}
                  options={outputFormats.map((f) => ({ value: f, label: f }))}
                />
              </div>
              <label className="flex items-center gap-1.5 text-xs text-textPrimary cursor-pointer">
                <input
                  type="checkbox"
                  checked={allowRevision}
                  onChange={(e) => setAllowRevision(e.target.checked)}
                />
                อนุญาตให้สร้าง Revision ใหม่เมื่อ Document Ref ซ้ำ (`allowRevision`)
              </label>

              <div className="space-y-1">
                <label
                  htmlFor="gen-variables-json"
                  className="block text-xs font-medium text-textSecondary"
                >
                  Variables JSON
                </label>
                <textarea
                  id="gen-variables-json"
                  rows={6}
                  value={variablesJson}
                  onChange={(e) => setVariablesJson(e.target.value)}
                  className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
                />
                {fieldErrors.variables && (
                  <p className="text-[11px] text-red-600">{fieldErrors.variables}</p>
                )}
              </div>

              <div className="space-y-1">
                <label
                  htmlFor="gen-dataset-params-json"
                  className="block text-xs font-medium text-textSecondary"
                >
                  Dataset Params JSON (ไม่บังคับ)
                </label>
                <textarea
                  id="gen-dataset-params-json"
                  rows={3}
                  value={datasetParamsJson}
                  onChange={(e) => setDatasetParamsJson(e.target.value)}
                  className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
                />
              </div>
            </div>
          </CardBlock>

          {generated && <GeneratorResultCard result={generated} />}
        </div>

        <PdfPreviewPanel
          className="h-full min-h-[420px]"
          title="Live PDF Preview (Pipeline B)"
          payload={previewPayloadKey}
          onPreview={effectiveSlug ? handlePreview : undefined}
        />
      </div>
    </div>
  );
}
