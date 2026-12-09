'use client';

import Editor from '@monaco-editor/react';

export type StudioTab = 'html' | 'schema' | 'variables';

interface StudioEditorPaneProps {
  activeTab: StudioTab;
  htmlBuffer: string;
  schemaBuffer: string;
  variablesBuffer: string;
  onTabChange: (tab: StudioTab) => void;
  onHtmlChange: (next: string) => void;
  onSchemaChange: (next: string) => void;
  onVariablesChange: (next: string) => void;
}

const STUDIO_TABS: readonly { id: StudioTab; label: string }[] = [
  { id: 'html', label: 'HTML / Scriban' },
  { id: 'schema', label: 'Variable Schema' },
  { id: 'variables', label: 'Sample Variables JSON' },
];

export function StudioEditorPane({
  activeTab,
  htmlBuffer,
  schemaBuffer,
  variablesBuffer,
  onTabChange,
  onHtmlChange,
  onSchemaChange,
  onVariablesChange,
}: StudioEditorPaneProps) {
  const activeValue =
    activeTab === 'html' ? htmlBuffer : activeTab === 'schema' ? schemaBuffer : variablesBuffer;

  return (
    <div className="w-full lg:w-1/2 flex flex-col min-h-0">
      <div className="h-9 bg-surfaceSubtle border-b border-border px-2 flex items-center gap-1 shrink-0">
        {STUDIO_TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            onClick={() => onTabChange(t.id)}
            className={`px-2.5 py-1 rounded-sm text-xs font-medium cursor-pointer ${
              activeTab === t.id
                ? 'bg-surface text-primaryDark border border-border'
                : 'text-textMuted hover:text-textPrimary'
            }`}
          >
            {t.label}
          </button>
        ))}
      </div>

      <div className="flex-1 min-h-[300px]">
        <Editor
          height="100%"
          language={activeTab === 'html' ? 'html' : 'json'}
          value={activeValue}
          onChange={(val) => {
            const next = val ?? '';
            if (activeTab === 'html') {
              onHtmlChange(next);
            } else if (activeTab === 'schema') {
              onSchemaChange(next);
            } else {
              onVariablesChange(next);
            }
          }}
          options={{
            minimap: { enabled: false },
            fontSize: 13,
            wordWrap: 'on',
            automaticLayout: true,
          }}
        />
      </div>
    </div>
  );
}
