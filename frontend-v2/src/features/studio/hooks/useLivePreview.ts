'use client';

import { useCallback, useEffect, useRef, useState } from 'react';
import { documentsApi } from '@/features/generator';
import { ApiError } from '@/lib/api/client';
import type { PreviewDocumentRequest } from '@/lib/api/types';

export interface PreviewErrorDetails {
  code?: string;
  detail?: string;
  errors?: Record<string, string>;
}

export interface UseLivePreviewOptions {
  request: PreviewDocumentRequest | null;
  enabled: boolean;
  debounceMs?: number;
}

function toPreviewError(err: unknown): { message: string; details: PreviewErrorDetails } {
  if (err instanceof ApiError) {
    const message = err.detail ?? err.message;
    return {
      message,
      details: { code: err.errorCode, detail: message, errors: err.fieldErrors },
    };
  }
  const message = err instanceof Error ? err.message : 'ไม่สามารถสร้างพรีวิวได้';
  return { message, details: { detail: message } };
}

async function fetchPreviewBlob(
  parsedRequest: PreviewDocumentRequest,
  signal: AbortSignal,
): Promise<{ blob: Blob; sizeBytes: number; latencyMs: number }> {
  const started = performance.now();
  const result = await documentsApi.preview(parsedRequest, signal);
  if (result.blob.type && !result.blob.type.toLowerCase().includes('pdf')) {
    throw new Error(`Unexpected preview MIME type: ${result.blob.type}`);
  }
  return {
    blob: result.blob,
    sizeBytes: result.contentLength ?? result.blob.size,
    latencyMs: Math.round(performance.now() - started),
  };
}

export function useLivePreview({ request, enabled, debounceMs = 800 }: UseLivePreviewOptions) {
  const [pdfUrl, setPdfUrl] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [errorDetails, setErrorDetails] = useState<PreviewErrorDetails | null>(null);
  const [latencyMs, setLatencyMs] = useState<number | null>(null);
  const [contentSizeBytes, setContentSizeBytes] = useState<number | null>(null);
  const [refreshTick, setRefreshTick] = useState(0);

  const urlRef = useRef<string | null>(null);
  const controllerRef = useRef<AbortController | null>(null);
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  const revokeUrl = useCallback(() => {
    if (urlRef.current) {
      URL.revokeObjectURL(urlRef.current);
      urlRef.current = null;
    }
  }, []);

  const triggerRefresh = useCallback(() => {
    setRefreshTick((t) => t + 1);
  }, []);

  const requestKey = request ? `${refreshTick}:${JSON.stringify(request)}` : null;

  useEffect(() => {
    if (timerRef.current) clearTimeout(timerRef.current);
    controllerRef.current?.abort();
    controllerRef.current = null;

    if (!enabled || !requestKey) {
      setLoading(false);
      return;
    }

    const jsonPart = requestKey.slice(requestKey.indexOf(':') + 1);
    const parsedRequest = JSON.parse(jsonPart) as PreviewDocumentRequest;
    const controller = new AbortController();
    controllerRef.current = controller;
    setLoading(true);
    setError(null);
    setErrorDetails(null);

    const run = async () => {
      try {
        const result = await fetchPreviewBlob(parsedRequest, controller.signal);
        if (controller.signal.aborted) return;
        revokeUrl();
        const nextUrl = URL.createObjectURL(result.blob);
        urlRef.current = nextUrl;
        setPdfUrl(nextUrl);
        setLatencyMs(result.latencyMs);
        setContentSizeBytes(result.sizeBytes);
      } catch (err) {
        if (controller.signal.aborted) return;
        const formatted = toPreviewError(err);
        setError(formatted.message);
        setErrorDetails(formatted.details);
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    };

    timerRef.current = setTimeout(() => void run(), Math.max(800, debounceMs));

    return () => {
      if (timerRef.current) clearTimeout(timerRef.current);
      controller.abort();
    };
  }, [debounceMs, enabled, requestKey, revokeUrl]);

  useEffect(
    () => () => {
      if (timerRef.current) clearTimeout(timerRef.current);
      controllerRef.current?.abort();
      revokeUrl();
    },
    [revokeUrl],
  );

  return {
    pdfUrl,
    loading,
    error,
    errorDetails,
    latencyMs,
    contentSizeBytes,
    triggerRefresh,
  };
}
