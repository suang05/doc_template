'use client';

import { CheckCircle2 } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { ConflictBanner } from '@/components/ui/ConflictBanner';
import { useStudioTemplateState } from '../hooks/useStudioTemplateState';
import { StudioEditorPane } from './StudioEditorPane';
import { StudioHistoryModal } from './StudioHistoryModal';
import { StudioPreviewSection } from './StudioPreviewSection';
import { StudioToolbar } from './StudioToolbar';

export interface TemplateStudioViewProps {
  templateId?: string;
}

export function TemplateStudioView({ templateId }: TemplateStudioViewProps) {
  const studio = useStudioTemplateState(templateId);

  return (
    <div className="flex flex-col h-full min-h-0 border border-border rounded-sm bg-surface overflow-hidden">
      <StudioToolbar
        templates={studio.templates}
        activeId={studio.activeId}
        template={studio.template}
        isDirty={studio.isDirty}
        isValidating={studio.isValidating}
        isSaving={studio.isSaving}
        onSelectTemplate={(id) => studio.setSelectedId(id)}
        onValidatePayload={() => void studio.handleValidatePayload()}
        onOpenHistory={() => studio.setHistoryOpen(true)}
        onSave={() => void studio.handleSave()}
      />

      {studio.conflictMsg && (
        <div className="p-2 border-b border-border bg-amber-50">
          <ConflictBanner
            message={studio.conflictMsg}
            onReload={studio.handleReloadAfterConflict}
          />
        </div>
      )}

      <div className="flex-1 flex flex-col lg:flex-row min-h-0">
        <StudioEditorPane
          activeTab={studio.activeTab}
          htmlBuffer={studio.htmlBuffer}
          schemaBuffer={studio.schemaBuffer}
          variablesBuffer={studio.variablesBuffer}
          onTabChange={studio.setActiveTab}
          onHtmlChange={studio.setHtmlChange}
          onSchemaChange={studio.setSchemaChange}
          onVariablesChange={studio.setVariablesBuffer}
        />

        <StudioPreviewSection
          pdfUrl={studio.preview.pdfUrl}
          previewLoading={studio.preview.loading}
          previewError={studio.preview.error}
          previewErrorDetails={studio.preview.errorDetails}
          renderLatencyMs={studio.preview.latencyMs}
          contentSizeBytes={studio.preview.contentSizeBytes}
          onRefreshPreview={studio.preview.triggerRefresh}
        />
      </div>

      {studio.template && (
        <StudioHistoryModal
          isOpen={studio.historyOpen}
          onClose={() => studio.setHistoryOpen(false)}
          template={studio.template}
          isBusy={studio.isMutating}
          onPublish={studio.handlePublish}
          onRollback={studio.handleRollback}
          onUploadDraftVersion={studio.handleUploadDraftVersion}
        />
      )}

      {studio.template && studio.latestVersion?.status === 'Draft' && (
        <div className="px-3 py-1.5 border-t border-border bg-surfaceSubtle text-[11px] flex items-center justify-between">
          <span className="text-textMuted">
            Draft v{studio.latestVersion.versionNumber} ({studio.latestVersion.format}) พร้อมเผยแพร่
          </span>
          <Button
            size="sm"
            variant="outline"
            icon={CheckCircle2}
            loading={studio.isPublishing}
            onClick={() => {
              if (studio.latestVersion) {
                void studio.handlePublish(studio.latestVersion.versionNumber);
              }
            }}
          >
            Publish v{studio.latestVersion.versionNumber}
          </Button>
        </div>
      )}
    </div>
  );
}
