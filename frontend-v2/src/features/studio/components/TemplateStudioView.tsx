'use client';

import { CheckCircle2 } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { ConflictBanner } from '@/components/ui/ConflictBanner';
import { useToast } from '@/components/ui/Toast';
import { useAuthContext } from '@/contexts/AuthContext';
import { useTemplateDetail, useTemplateMutations, useTemplates } from '@/features/templates';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { PreviewDocumentRequest } from '@/lib/api/types';
import { useLivePreview } from '../hooks/useLivePreview';
import { StudioEditorPane, type StudioTab } from './StudioEditorPane';
import { StudioHistoryModal } from './StudioHistoryModal';
import { StudioPreviewSection } from './StudioPreviewSection';
import { StudioToolbar } from './StudioToolbar';

const DEFAULT_HTML = `<!doctype html>
<html lang="th">
<head><meta charset="utf-8" /><style>body{font-family:'TH Sarabun New',sans-serif;letter-spacing:normal;padding:24px;}</style></head>
<body>
  <h1>ใบแจ้งหนี้ / Invoice</h1>
  <p>ลูกค้า: {{ customerName }}</p>
</body>
</html>`;

export interface TemplateStudioViewProps {
  templateId?: string;
}

export function TemplateStudioView({ templateId }: TemplateStudioViewProps) {
  const { toast } = useToast();
  const { setHasUnsavedChanges } = useAuthContext();

  const templatesQuery = useTemplates({ page: 1, pageSize: 100 });
  const [selectedId, setSelectedId] = useState<string>(templateId ?? '');
  const activeId = selectedId || templateId || templatesQuery.data?.data?.[0]?.id || null;

  const detailQuery = useTemplateDetail(activeId);
  const { updateTemplate, uploadVersion, publishVersion, rollbackVersion, validatePayload } =
    useTemplateMutations();

  const template = detailQuery.data?.data?.data ?? null;
  const latestVersion = useMemo(() => {
    if (!template?.versions.length) return null;
    return [...template.versions].sort((a, b) => b.versionNumber - a.versionNumber)[0] ?? null;
  }, [template]);

  const [activeTab, setActiveTab] = useState<StudioTab>('html');
  const [htmlBuffer, setHtmlBuffer] = useState(DEFAULT_HTML);
  const [schemaBuffer, setSchemaBuffer] = useState('{}');
  const [variablesBuffer, setVariablesBuffer] = useState(
    '{\n  "customerName": "บริษัท สัมมากร จำกัด (มหาชน)"\n}',
  );
  const [isDirty, setIsDirty] = useState(false);
  const [conflictMsg, setConflictMsg] = useState<string | null>(null);
  const [historyOpen, setHistoryOpen] = useState(false);

  useEffect(() => {
    if (!template || isDirty) return;
    setSchemaBuffer(latestVersion?.variableSchema ?? '{}');
    setConflictMsg(null);
  }, [isDirty, latestVersion?.variableSchema, template]);

  useEffect(() => {
    setHasUnsavedChanges(isDirty);
    return () => setHasUnsavedChanges(false);
  }, [isDirty, setHasUnsavedChanges]);

  const previewRequest = useMemo<PreviewDocumentRequest | null>(() => {
    let parsedVars: Record<string, unknown> = {};
    try {
      parsedVars = variablesBuffer.trim()
        ? (JSON.parse(variablesBuffer) as Record<string, unknown>)
        : {};
    } catch {
      return null;
    }

    if (activeTab === 'html' || !template || latestVersion?.format === 'Html') {
      return {
        inlineTemplateContent: htmlBuffer,
        inlineTemplateFormat: 'Html',
        outputFormat: 'Pdf',
        variables: parsedVars,
      };
    }

    return {
      templateSlug: template.slug,
      templateVersionNumber:
        latestVersion?.versionNumber ?? template.publishedVersionNumber ?? undefined,
      outputFormat: 'Pdf',
      variables: parsedVars,
    };
  }, [activeTab, htmlBuffer, latestVersion, template, variablesBuffer]);

  const preview = useLivePreview({
    request: previewRequest,
    enabled: Boolean(previewRequest),
    debounceMs: 800,
  });

  const handleConflictAwareError = (err: unknown, fallback: string) => {
    if (err instanceof ApiError && (err.status === 412 || err.status === 428)) {
      setConflictMsg(
        err.detail ??
          'แม่แบบถูกแก้ไขโดยผู้ใช้อื่นแล้ว (412 Precondition Failed) — ระบบยังเก็บโค้ดใน Editor ไว้ให้',
      );
      return;
    }
    toast(extractErrorMessage(err, fallback), 'error');
  };

  const handleSave = async () => {
    if (!template) return;
    setConflictMsg(null);
    try {
      await updateTemplate.mutateAsync({
        id: template.id,
        version: template.version,
        body: {
          name: template.name,
          category: template.category,
          draftVersionNumber:
            latestVersion?.status === 'Draft' ? latestVersion.versionNumber : null,
          variableSchema: schemaBuffer.trim() || null,
        },
      });
      setIsDirty(false);
      toast('บันทึกการเปลี่ยนแปลงแม่แบบสำเร็จ', 'success');
    } catch (err) {
      handleConflictAwareError(err, 'บันทึกแม่แบบไม่สำเร็จ');
    }
  };

  const handleValidatePayload = async () => {
    if (!template) return;
    try {
      const payload = JSON.parse(variablesBuffer) as Record<string, unknown>;
      const res = await validatePayload.mutateAsync({
        id: template.id,
        body: { versionNumber: latestVersion?.versionNumber ?? null, payload },
      });
      if (res.data.valid) {
        toast('Payload ผ่านการตรวจสอบ JSON Schema ครบถ้วน', 'success');
      } else {
        toast(`พบข้อผิดพลาด ${res.data.errors.length} จุดใน Payload`, 'error');
      }
    } catch (err) {
      toast(extractErrorMessage(err, 'ตรวจสอบ Payload ไม่สำเร็จ'), 'error');
    }
  };

  const handlePublish = async (verNum: number) => {
    if (!template) return;
    try {
      await publishVersion.mutateAsync({
        id: template.id,
        version: template.version,
        body: { versionNumber: verNum },
      });
      toast(`เผยแพร่รุ่น v${verNum} สำเร็จ`, 'success');
      setHistoryOpen(false);
    } catch (err) {
      handleConflictAwareError(err, 'เผยแพร่รุ่นไม่สำเร็จ');
    }
  };

  const handleRollback = async (verNum: number) => {
    if (!template) return;
    try {
      await rollbackVersion.mutateAsync({
        id: template.id,
        version: template.version,
        body: { targetVersionNumber: verNum },
      });
      toast(`ย้อนกลับไปรุ่น v${verNum} สำเร็จ`, 'success');
      setHistoryOpen(false);
    } catch (err) {
      handleConflictAwareError(err, 'ย้อนรุ่นไม่สำเร็จ');
    }
  };

  const handleUploadDraftVersion = async (file: File) => {
    if (!template) return;
    const fd = new FormData();
    fd.append('File', file);
    if (schemaBuffer.trim()) fd.append('VariableSchemaJson', schemaBuffer.trim());
    try {
      await uploadVersion.mutateAsync({ id: template.id, version: template.version, formData: fd });
      toast('อัปโหลดรุ่น Draft ใหม่สำเร็จ', 'success');
    } catch (err) {
      handleConflictAwareError(err, 'อัปโหลดรุ่นใหม่ไม่สำเร็จ');
    }
  };

  const isMutating =
    updateTemplate.isPending ||
    uploadVersion.isPending ||
    publishVersion.isPending ||
    rollbackVersion.isPending;

  return (
    <div className="flex flex-col h-full min-h-0 border border-border rounded-sm bg-surface overflow-hidden">
      <StudioToolbar
        templates={templatesQuery.data?.data ?? []}
        activeId={activeId}
        template={template}
        isDirty={isDirty}
        isValidating={validatePayload.isPending}
        isSaving={updateTemplate.isPending}
        onSelectTemplate={(id) => {
          setSelectedId(id);
          setIsDirty(false);
          setConflictMsg(null);
        }}
        onValidatePayload={() => void handleValidatePayload()}
        onOpenHistory={() => setHistoryOpen(true)}
        onSave={() => void handleSave()}
      />

      {conflictMsg && (
        <div className="p-2 border-b border-border bg-amber-50">
          <ConflictBanner
            message={conflictMsg}
            onReload={() => {
              setIsDirty(false);
              setConflictMsg(null);
              void detailQuery.refetch();
            }}
          />
        </div>
      )}

      <div className="flex-1 flex flex-col lg:flex-row min-h-0">
        <StudioEditorPane
          activeTab={activeTab}
          htmlBuffer={htmlBuffer}
          schemaBuffer={schemaBuffer}
          variablesBuffer={variablesBuffer}
          onTabChange={setActiveTab}
          onHtmlChange={(next) => {
            setHtmlBuffer(next);
            setIsDirty(true);
          }}
          onSchemaChange={(next) => {
            setSchemaBuffer(next);
            setIsDirty(true);
          }}
          onVariablesChange={setVariablesBuffer}
        />

        <StudioPreviewSection
          pdfUrl={preview.pdfUrl}
          previewLoading={preview.loading}
          previewError={preview.error}
          previewErrorDetails={preview.errorDetails}
          renderLatencyMs={preview.latencyMs}
          contentSizeBytes={preview.contentSizeBytes}
          onRefreshPreview={preview.triggerRefresh}
        />
      </div>

      {template && (
        <StudioHistoryModal
          isOpen={historyOpen}
          onClose={() => setHistoryOpen(false)}
          template={template}
          isBusy={isMutating}
          onPublish={handlePublish}
          onRollback={handleRollback}
          onUploadDraftVersion={handleUploadDraftVersion}
        />
      )}

      {template && latestVersion?.status === 'Draft' && (
        <div className="px-3 py-1.5 border-t border-border bg-surfaceSubtle text-[11px] flex items-center justify-between">
          <span className="text-textMuted">
            Draft v{latestVersion.versionNumber} ({latestVersion.format}) พร้อมเผยแพร่
          </span>
          <Button
            size="sm"
            variant="outline"
            icon={CheckCircle2}
            loading={publishVersion.isPending}
            onClick={() => void handlePublish(latestVersion.versionNumber)}
          >
            Publish v{latestVersion.versionNumber}
          </Button>
        </div>
      )}
    </div>
  );
}
