'use client';

import { History, Save, ShieldCheck } from 'lucide-react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Select } from '@/components/ui/Select';
import type { TemplateDto, TemplateSummaryDto } from '@/lib/api/types';

interface StudioToolbarProps {
  templates: TemplateSummaryDto[];
  activeId: string | null;
  template: TemplateDto | null;
  isDirty: boolean;
  isValidating: boolean;
  isSaving: boolean;
  onSelectTemplate: (id: string) => void;
  onValidatePayload: () => void;
  onOpenHistory: () => void;
  onSave: () => void;
}

export function StudioToolbar({
  templates,
  activeId,
  template,
  isDirty,
  isValidating,
  isSaving,
  onSelectTemplate,
  onValidatePayload,
  onOpenHistory,
  onSave,
}: StudioToolbarProps) {
  return (
    <div className="px-3 py-2 border-b border-border bg-surfaceSubtle flex flex-wrap items-center justify-between gap-2 shrink-0">
      <div className="flex items-center gap-2 min-w-0">
        <div className="w-56">
          <Select
            value={activeId ?? ''}
            onChange={(e) => onSelectTemplate(e.target.value)}
            options={templates.map((t) => ({
              value: t.id,
              label: `${t.name} (${t.slug})`,
            }))}
          />
        </div>
        {template && (
          <>
            <Badge variant="neutral">ETag v{template.version}</Badge>
            {template.publishedVersionNumber ? (
              <Badge variant="success">Published v{template.publishedVersionNumber}</Badge>
            ) : (
              <Badge variant="warning">Draft</Badge>
            )}
            {isDirty && <Badge variant="warning">Unsaved</Badge>}
          </>
        )}
      </div>

      <div className="flex items-center gap-1.5">
        <Button
          size="sm"
          variant="outline"
          icon={ShieldCheck}
          disabled={!template}
          loading={isValidating}
          onClick={onValidatePayload}
        >
          ตรวจ Payload
        </Button>
        <Button
          size="sm"
          variant="outline"
          icon={History}
          disabled={!template}
          onClick={onOpenHistory}
        >
          รุ่น / Publish
        </Button>
        <Button size="sm" icon={Save} disabled={!template} loading={isSaving} onClick={onSave}>
          บันทึก (If-Match)
        </Button>
      </div>
    </div>
  );
}
