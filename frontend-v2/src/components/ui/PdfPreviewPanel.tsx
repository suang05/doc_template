'use client';

import {
  AlertCircle,
  ExternalLink,
  Eye,
  FileText,
  Loader2,
  Maximize2,
  Printer,
  RotateCcw,
} from 'lucide-react';
import type React from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';

export interface PdfPreviewPanelProps {
  payload: string;
  /** Preview generator callback (e.g. POST /api/proxy/v1/documents/preview) supporting AbortSignal. */
  onPreview?: (payload: string, signal: AbortSignal) => Promise<Blob>;
  title?: string;
  badge?: React.ReactNode;
  emptySlot?: React.ReactNode;
  className?: string;
  showToolbar?: boolean;
  debounceMs?: number;
}

interface ToolButtonProps {
  icon: React.ReactNode;
  label: string;
  onClick: () => void;
  disabled?: boolean;
}

const ToolButton: React.FC<ToolButtonProps> = ({ icon, label, onClick, disabled }) => (
  <button
    type="button"
    onClick={onClick}
    disabled={disabled}
    title={label}
    aria-label={label}
    className="w-6 h-6 flex items-center justify-center rounded-sm text-textMuted hover:text-textPrimary hover:bg-slate-100 transition-colors cursor-pointer disabled:opacity-30 disabled:cursor-not-allowed"
  >
    {icon}
  </button>
);

async function fetchValidatedPdfBlob(
  onPreview: (payload: string, signal: AbortSignal) => Promise<Blob>,
  payload: string,
  signal: AbortSignal,
): Promise<Blob> {
  const blob = await onPreview(payload, signal);
  if (blob.type && !blob.type.toLowerCase().includes('pdf')) {
    throw new Error(`Unexpected preview content type: ${blob.type}`);
  }
  return blob;
}

async function loadPdfBlobResult(
  onPreview: (payload: string, signal: AbortSignal) => Promise<Blob>,
  payload: string,
  signal: AbortSignal,
): Promise<{ blob?: Blob; error?: string }> {
  try {
    const blob = await fetchValidatedPdfBlob(onPreview, payload, signal);
    return { blob };
  } catch (err) {
    return { error: err instanceof Error ? err.message : 'ไม่สามารถสร้าง PDF Preview ได้' };
  }
}

export const PdfPreviewPanel: React.FC<PdfPreviewPanelProps> = ({
  payload,
  onPreview,
  title = 'Live PDF Preview',
  badge,
  emptySlot,
  className = '',
  showToolbar = true,
  debounceMs = 800,
}) => {
  const containerRef = useRef<HTMLDivElement>(null);
  const iframeRef = useRef<HTMLIFrameElement>(null);
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const controllerRef = useRef<AbortController | null>(null);
  const urlRef = useRef<string | null>(null);

  const [pdfUrl, setPdfUrl] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [previewError, setPreviewError] = useState<string | null>(null);

  const revoke = useCallback(() => {
    if (urlRef.current) {
      URL.revokeObjectURL(urlRef.current);
      urlRef.current = null;
    }
  }, []);

  const schedule = useCallback(
    (nextPayload: string) => {
      if (timerRef.current) clearTimeout(timerRef.current);
      controllerRef.current?.abort();
      controllerRef.current = null;

      if (!onPreview) {
        revoke();
        setPdfUrl(null);
        setPreviewError(null);
        setLoading(false);
        return;
      }

      setLoading(true);
      setPreviewError(null);

      const controller = new AbortController();
      controllerRef.current = controller;

      timerRef.current = setTimeout(
        async () => {
          const result = await loadPdfBlobResult(onPreview, nextPayload, controller.signal);
          if (controller.signal.aborted) return;
          if (result.blob) {
            revoke();
            const nextUrl = URL.createObjectURL(result.blob);
            urlRef.current = nextUrl;
            setPdfUrl(nextUrl);
          } else if (result.error) {
            setPreviewError(result.error);
          }
          setLoading(false);
        },
        Math.max(800, debounceMs),
      );
    },
    [onPreview, revoke, debounceMs],
  );

  useEffect(() => {
    schedule(payload);
  }, [payload, schedule]);

  useEffect(
    () => () => {
      if (timerRef.current) clearTimeout(timerRef.current);
      controllerRef.current?.abort();
      revoke();
    },
    [revoke],
  );

  const handleFullscreen = () => containerRef.current?.requestFullscreen().catch(() => undefined);
  const handleReset = () => {
    const frame = iframeRef.current;
    if (frame && pdfUrl) {
      frame.src = '';
      frame.src = pdfUrl;
    }
  };
  const handlePrint = () => iframeRef.current?.contentWindow?.print();
  const handleNewTab = () => {
    if (pdfUrl) {
      window.open(pdfUrl, '_blank', 'noopener,noreferrer');
    }
  };

  return (
    <div
      ref={containerRef}
      className={`flex flex-col bg-slate-200 rounded-sm border border-border overflow-hidden relative ${className}`}
    >
      {showToolbar && (
        <div className="absolute top-0 left-0 right-0 bg-white border-b border-border px-2.5 h-10 flex items-center justify-between z-20 shadow-sm">
          <div className="flex items-center gap-2 min-w-0">
            <Eye className="w-4 h-4 text-textMuted shrink-0" />
            <span className="text-xs font-medium text-textSecondary">{title}</span>
            {badge && <span className="shrink-0">{badge}</span>}
          </div>

          <div className="flex items-center gap-1 shrink-0 ml-2">
            {loading && (
              <span className="text-[11px] text-textMuted flex items-center gap-1 mr-1">
                <Loader2 className="w-3 h-3 animate-spin text-primary" />
                กำลังสร้าง...
              </span>
            )}
            <div className="w-px h-4 bg-border mx-1" />
            <ToolButton
              icon={<RotateCcw className="w-3.5 h-3.5" />}
              label="รีเซ็ต"
              onClick={handleReset}
              disabled={!pdfUrl}
            />
            <ToolButton
              icon={<Printer className="w-3.5 h-3.5" />}
              label="พิมพ์"
              onClick={handlePrint}
              disabled={!pdfUrl}
            />
            <ToolButton
              icon={<ExternalLink className="w-3.5 h-3.5" />}
              label="เปิดแท็บใหม่"
              onClick={handleNewTab}
              disabled={!pdfUrl}
            />
            <ToolButton
              icon={<Maximize2 className="w-3.5 h-3.5" />}
              label="เต็มจอ"
              onClick={handleFullscreen}
            />
          </div>
        </div>
      )}

      <div className={`flex-1 w-full h-full ${showToolbar ? 'pt-10' : ''}`}>
        {pdfUrl ? (
          <iframe
            ref={iframeRef}
            src={pdfUrl}
            className="w-full h-full border-none bg-white"
            title={title}
          />
        ) : loading ? (
          <div className="h-full flex flex-col items-center justify-center bg-white p-6 text-center">
            <Loader2 className="w-7 h-7 animate-spin text-primary mb-3" />
            <p className="text-sm font-medium text-textSecondary">กำลังสร้าง Preview...</p>
          </div>
        ) : previewError ? (
          <div className="h-full flex flex-col items-center justify-center bg-white p-6 text-center gap-2">
            <AlertCircle className="w-9 h-9 text-red-400" />
            <p className="text-xs font-medium text-red-600">{previewError}</p>
          </div>
        ) : emptySlot ? (
          <div className="h-full flex flex-col items-center justify-center bg-white p-6 text-center">
            {emptySlot}
          </div>
        ) : (
          <div className="h-full flex flex-col items-center justify-center bg-white p-6 text-center">
            <FileText className="w-12 h-12 text-slate-200 mb-3" />
            <p className="text-sm font-medium text-textSecondary">ไม่มีข้อมูล Preview</p>
          </div>
        )}
      </div>
    </div>
  );
};
