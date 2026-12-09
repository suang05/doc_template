// @vitest-environment jsdom
import { act, render, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PdfPreviewPanel } from '@/components/ui/PdfPreviewPanel';

describe('Studio / PDF Preview Browser Memory & Abort Hygiene (RTL)', () => {
  const createdUrls: string[] = [];
  const revokedUrls: string[] = [];

  beforeEach(() => {
    createdUrls.length = 0;
    revokedUrls.length = 0;
    vi.useFakeTimers();

    vi.stubGlobal('URL', {
      ...URL,
      createObjectURL: vi.fn(() => {
        const next = `blob:preview-${createdUrls.length + 1}`;
        createdUrls.push(next);
        return next;
      }),
      revokeObjectURL: vi.fn((url: string) => {
        revokedUrls.push(url);
      }),
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('debounces >= 800ms, aborts superseded requests, and revokes Blob URLs deterministically on update & unmount', async () => {
    const signals: AbortSignal[] = [];
    const onPreview = vi.fn(async (_payload: string, signal: AbortSignal) => {
      signals.push(signal);
      return new Blob(['%PDF-1.4'], { type: 'application/pdf' });
    });

    const { rerender, unmount } = render(
      <PdfPreviewPanel payload="first" onPreview={onPreview} debounceMs={400} />,
    );

    // Must enforce minimum 800ms debounce even if a smaller value was passed
    await act(async () => {
      vi.advanceTimersByTime(600);
    });
    expect(onPreview).not.toHaveBeenCalled();

    // Trigger rapid second edit before 800ms elapses
    rerender(<PdfPreviewPanel payload="second" onPreview={onPreview} debounceMs={400} />);

    await act(async () => {
      vi.advanceTimersByTime(850);
    });

    expect(onPreview).toHaveBeenCalledTimes(1);
    expect(onPreview.mock.calls[0]?.[0]).toBe('second');
    expect(createdUrls).toEqual(['blob:preview-1']);

    // Trigger third edit -> previous blob URL must be revoked when new preview resolves
    rerender(<PdfPreviewPanel payload="third" onPreview={onPreview} debounceMs={800} />);
    await act(async () => {
      vi.advanceTimersByTime(850);
    });

    expect(onPreview).toHaveBeenCalledTimes(2);
    expect(signals[0]?.aborted).toBe(true);
    expect(revokedUrls).toContain('blob:preview-1');
    expect(createdUrls).toEqual(['blob:preview-1', 'blob:preview-2']);

    // Unmount -> active blob URL must be revoked
    unmount();
    expect(revokedUrls).toContain('blob:preview-2');
  });

  it('rejects non-PDF preview blobs safely instead of rendering untrusted MIME in iframe', async () => {
    vi.useRealTimers();
    const onPreview = vi.fn(
      async () => new Blob(['<script>alert(1)</script>'], { type: 'text/html' }),
    );

    const { findByText } = render(
      <PdfPreviewPanel payload="bad" onPreview={onPreview} debounceMs={800} />,
    );

    await waitFor(
      async () => {
        expect(await findByText(/Unexpected preview content type/)).toBeInTheDocument();
      },
      { timeout: 2500 },
    );
    expect(createdUrls).toHaveLength(0);
  });
});
