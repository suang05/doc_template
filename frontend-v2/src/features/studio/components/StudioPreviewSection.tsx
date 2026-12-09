'use client';

import { AlertTriangle, Eye, Loader2, RefreshCw } from 'lucide-react';
import type React from 'react';
import { Button } from '@/components/ui/Button';
import type { PreviewErrorDetails } from '../hooks/useLivePreview';

export interface StudioPreviewSectionProps {
  pdfUrl: string | null;
  previewLoading: boolean;
  previewError: string | null;
  previewErrorDetails?: PreviewErrorDetails | null;
  renderLatencyMs: number | null;
  contentSizeBytes: number | null;
  onRefreshPreview: () => void;
}

function PreviewStatusIndicator({
  loading,
  latencyMs,
  sizeBytes,
}: {
  loading: boolean;
  latencyMs: number | null;
  sizeBytes: number | null;
}) {
  if (loading) {
    return (
      <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-[2px] text-[10px] font-mono bg-blue-50 text-blue-700 border border-blue-200">
        <Loader2 className="w-3 h-3 animate-spin" />
        เรนเดอร์...
      </span>
    );
  }
  if (latencyMs === null) return null;
  return (
    <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-[2px] text-[10px] font-mono bg-emerald-50 text-emerald-700 border border-emerald-200">
      {latencyMs}ms · {sizeBytes ? `${(sizeBytes / 1024).toFixed(1)} KB` : 'PDF'}
    </span>
  );
}

function PreviewErrorCard({
  error,
  details,
  onRetry,
}: {
  error: string;
  details?: PreviewErrorDetails | null;
  onRetry: () => void;
}) {
  const errorEntries = details?.errors ? Object.entries(details.errors) : [];
  return (
    <div className="bg-white border border-border p-4 rounded-sm text-left text-xs text-red-600 space-y-2.5 max-w-md shadow-sm mx-4">
      <div className="flex items-center gap-2">
        <AlertTriangle className="w-5 h-5 text-red-500 shrink-0" />
        <span className="font-semibold text-textPrimary">ไม่สามารถสร้างพรีวิวได้</span>
        {details?.code && (
          <span className="ml-auto font-mono text-[10px] bg-red-50 text-red-700 px-1.5 py-0.5 rounded-[2px] border border-red-200">
            {details.code}
          </span>
        )}
      </div>
      <p className="text-[11px] text-textMuted font-mono bg-slate-50 p-2 rounded-sm border border-slate-200 whitespace-pre-wrap">
        {details?.detail || error}
      </p>
      {errorEntries.length > 0 && (
        <ul className="list-disc list-inside text-[11px] text-red-700 space-y-0.5">
          {errorEntries.map(([key, msg]) => (
            <li key={key}>
              <strong className="font-mono">{key}:</strong> {msg}
            </li>
          ))}
        </ul>
      )}
      <div className="flex justify-end">
        <Button variant="outline" size="sm" icon={RefreshCw} onClick={onRetry}>
          ลองใหม่อีกครั้ง
        </Button>
      </div>
    </div>
  );
}

export const StudioPreviewSection: React.FC<StudioPreviewSectionProps> = ({
  pdfUrl,
  previewLoading,
  previewError,
  previewErrorDetails,
  renderLatencyMs,
  contentSizeBytes,
  onRefreshPreview,
}) => {
  return (
    <div className="w-full lg:w-1/2 flex flex-col h-full bg-slate-100 min-w-0 border-l border-border">
      <div className="h-9 bg-surfaceSubtle border-b border-border px-3 flex items-center justify-between shrink-0">
        <div className="flex items-center gap-2">
          <span className="text-[11px] font-semibold text-textSecondary flex items-center gap-1.5">
            <Eye className="w-3.5 h-3.5 text-primary" />
            Live PDF Preview (Gotenberg)
          </span>
          <PreviewStatusIndicator
            loading={previewLoading}
            latencyMs={renderLatencyMs}
            sizeBytes={contentSizeBytes}
          />
        </div>

        <div className="flex items-center gap-2">
          {pdfUrl && (
            <a
              href={pdfUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="px-2 py-0.5 bg-primary/10 text-primary hover:bg-primary/20 rounded-[2px] text-[10px] font-semibold transition-colors"
            >
              เปิดแท็บใหม่
            </a>
          )}
          <button
            type="button"
            onClick={onRefreshPreview}
            className="p-1 rounded-[2px] text-textMuted hover:bg-slate-200 transition-colors cursor-pointer"
            title="รีเฟรช Preview"
            aria-label="รีเฟรช Preview"
          >
            <RefreshCw
              className={`w-3.5 h-3.5 ${previewLoading ? 'animate-spin text-primary' : ''}`}
            />
          </button>
        </div>
      </div>

      <div className="flex-1 relative flex flex-col overflow-hidden items-center justify-center">
        {previewLoading && !pdfUrl ? (
          <div className="flex flex-col items-center justify-center text-xs text-textMuted gap-2">
            <Loader2 className="w-6 h-6 animate-spin text-primary" />
            <span>กำลังจำลองเอกสาร PDF...</span>
          </div>
        ) : previewError ? (
          <PreviewErrorCard
            error={previewError}
            details={previewErrorDetails}
            onRetry={onRefreshPreview}
          />
        ) : pdfUrl ? (
          <iframe
            src={`${pdfUrl}#toolbar=0`}
            className="w-full h-full border-none bg-white"
            title="PDF Live Preview"
          />
        ) : (
          <div className="text-xs text-textMuted flex flex-col items-center gap-2">
            <Eye className="w-6 h-6 text-border" />
            <p>พิมพ์โค้ด HTML หรือเลือกแม่แบบเพื่อดู Live PDF Preview</p>
          </div>
        )}
      </div>
    </div>
  );
};
