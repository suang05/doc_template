'use client';

import { useEffect, useMemo, useState } from 'react';
import { useToast } from '@/components/ui/Toast';
import { useAuthContext } from '@/contexts/AuthContext';
import {
  useTemplateDetail,
  useTemplateMutations,
  useTemplates,
  useTemplateVersionSource,
} from '@/features/templates';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { StudioTab } from '../components/StudioEditorPane';
import {
  buildStudioPreviewRequest,
  DEFAULT_VARIABLES_JSON,
  STARTER_HTML,
} from '../lib/studioDefaults';
import { useLivePreview } from './useLivePreview';

export function useStudioTemplateState(initialTemplateId?: string) {
  const { toast } = useToast();
  const { setHasUnsavedChanges } = useAuthContext();

  const templatesQuery = useTemplates({ page: 1, pageSize: 100 });
  const [selectedId, setSelectedId] = useState<string>(initialTemplateId ?? '');
  const activeId = selectedId || initialTemplateId || templatesQuery.data?.data?.[0]?.id || null;

  const detailQuery = useTemplateDetail(activeId);
  const { updateTemplate, uploadVersion, publishVersion, rollbackVersion, validatePayload } =
    useTemplateMutations();

  const template = detailQuery.data?.data?.data ?? null;
  const latestVersion = useMemo(() => {
    if (!template?.versions.length) return null;
    return [...template.versions].sort((a, b) => b.versionNumber - a.versionNumber)[0] ?? null;
  }, [template]);

  const isHtmlTemplate = !latestVersion || latestVersion.format === 'Html';
  const sourceQuery = useTemplateVersionSource(
    template?.id ?? null,
    latestVersion?.versionNumber ?? null,
    Boolean(template && latestVersion && isHtmlTemplate),
  );

  const [activeTab, setActiveTab] = useState<StudioTab>('html');
  const [htmlBuffer, setHtmlBuffer] = useState(STARTER_HTML);
  const [schemaBuffer, setSchemaBuffer] = useState('{}');
  const [variablesBuffer, setVariablesBuffer] = useState(DEFAULT_VARIABLES_JSON);
  const [htmlDirty, setHtmlDirty] = useState(false);
  const [schemaDirty, setSchemaDirty] = useState(false);
  const [conflictMsg, setConflictMsg] = useState<string | null>(null);
  const [historyOpen, setHistoryOpen] = useState(false);

  const isDirty = htmlDirty || schemaDirty;

  // Reset buffers cleanly when switching templates so content never bleeds across templates.
  useEffect(() => {
    if (!activeId) return;
    setHtmlDirty(false);
    setSchemaDirty(false);
    setConflictMsg(null);
    setHtmlBuffer(STARTER_HTML);
    setSchemaBuffer('{}');
  }, [activeId]);

  useEffect(() => {
    if (!template) return;
    if (!isHtmlTemplate) {
      setActiveTab('schema');
    }
    if (!schemaDirty) {
      setSchemaBuffer(latestVersion?.variableSchema ?? '{}');
    }
  }, [isHtmlTemplate, latestVersion?.variableSchema, schemaDirty, template]);

  useEffect(() => {
    if (isHtmlTemplate && !htmlDirty && typeof sourceQuery.data === 'string') {
      setHtmlBuffer(sourceQuery.data);
    }
  }, [htmlDirty, isHtmlTemplate, sourceQuery.data]);

  useEffect(() => {
    setHasUnsavedChanges(isDirty);
    return () => setHasUnsavedChanges(false);
  }, [isDirty, setHasUnsavedChanges]);

  const previewRequest = useMemo(
    () =>
      buildStudioPreviewRequest(
        isHtmlTemplate,
        htmlBuffer,
        variablesBuffer,
        template,
        latestVersion,
      ),
    [htmlBuffer, isHtmlTemplate, latestVersion, template, variablesBuffer],
  );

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
      if (isHtmlTemplate && htmlDirty) {
        const fd = new FormData();
        const htmlBlob = new Blob([htmlBuffer], { type: 'text/html' });
        fd.append('File', htmlBlob, `${template.slug}.html`);
        if (schemaBuffer.trim()) fd.append('VariableSchemaJson', schemaBuffer.trim());
        await uploadVersion.mutateAsync({
          id: template.id,
          version: template.version,
          formData: fd,
        });
        setHtmlDirty(false);
        setSchemaDirty(false);
        toast('บันทึกโค้ด HTML เป็นรุ่น Draft ใหม่สำเร็จ', 'success');
        return;
      }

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
      setSchemaDirty(false);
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

  const handleReloadAfterConflict = () => {
    setHtmlDirty(false);
    setSchemaDirty(false);
    setConflictMsg(null);
    void detailQuery.refetch();
    void sourceQuery.refetch();
  };

  const isSaving = updateTemplate.isPending || uploadVersion.isPending;
  const isMutating = isSaving || publishVersion.isPending || rollbackVersion.isPending;

  return {
    templates: templatesQuery.data?.data ?? [],
    activeId,
    setSelectedId,
    template,
    latestVersion,
    activeTab,
    setActiveTab,
    htmlBuffer,
    setHtmlChange: (next: string) => {
      setHtmlBuffer(next);
      setHtmlDirty(true);
    },
    schemaBuffer,
    setSchemaChange: (next: string) => {
      setSchemaBuffer(next);
      setSchemaDirty(true);
    },
    variablesBuffer,
    setVariablesBuffer,
    isDirty,
    conflictMsg,
    historyOpen,
    setHistoryOpen,
    preview,
    isSaving,
    isMutating,
    isValidating: validatePayload.isPending,
    isPublishing: publishVersion.isPending,
    handleSave,
    handleValidatePayload,
    handlePublish,
    handleRollback,
    handleUploadDraftVersion,
    handleReloadAfterConflict,
  };
}
