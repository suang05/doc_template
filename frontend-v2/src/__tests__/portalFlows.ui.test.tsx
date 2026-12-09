// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { setupServer } from 'msw/node';
import type React from 'react';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { SupportModeBanner } from '@/components/layout/SupportModeBanner';
import { Modal } from '@/components/ui/Modal';
import { ToastProvider } from '@/components/ui/Toast';
import { BatchEnqueueModal } from '@/features/jobs/components/BatchEnqueueModal';
import { TemplateStudioView } from '@/features/studio';

vi.mock('@monaco-editor/react', () => ({
  default: ({
    value,
    onChange,
  }: {
    value?: string;
    onChange?: (val: string | undefined) => void;
  }) => (
    <textarea
      data-testid="mock-monaco-editor"
      value={value}
      onChange={(e) => onChange?.(e.target.value)}
    />
  ),
}));

const pushMock = vi.fn();
const refreshMock = vi.fn();
const clearActiveTenantMock = vi.fn(async () => undefined);

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock, refresh: refreshMock, replace: vi.fn() }),
  usePathname: () => '/templates',
  useSearchParams: () => new URLSearchParams(),
}));

vi.mock('@/contexts/AuthContext', () => ({
  useAuthContext: () => ({
    isSuperAdmin: true,
    tenantId: '11111111-1111-4111-8111-111111111111',
    tenantName: 'Acme Insurance',
    tenantRole: 'Admin',
    systemRole: 'SuperAdmin',
    clearActiveTenant: clearActiveTenantMock,
    setHasUnsavedChanges: vi.fn(),
  }),
}));

const server = setupServer();

function withProviders(ui: React.ReactNode) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return (
    <QueryClientProvider client={qc}>
      <ToastProvider>{ui}</ToastProvider>
    </QueryClientProvider>
  );
}

describe('Portal UI Flows Integration (RTL + MSW)', () => {
  beforeAll(() => server.listen({ onUnhandledRequest: 'error' }));
  afterEach(() => {
    server.resetHandlers();
    vi.clearAllMocks();
  });
  afterAll(() => server.close());

  it('renders Audited SuperAdmin SupportModeBanner and exits cleanly to Control Plane', async () => {
    const user = userEvent.setup();
    render(<SupportModeBanner />);

    expect(screen.getByText(/Audited SuperAdmin Support Mode/i)).toBeInTheDocument();
    expect(screen.getByText('Acme Insurance')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /กลับ Control Plane/ }));
    expect(clearActiveTenantMock).toHaveBeenCalledTimes(1);
    expect(pushMock).toHaveBeenCalledWith('/management/tenants');
  });

  it('traps Tab/Shift+Tab keyboard focus inside Modal and closes on Escape', () => {
    const onClose = vi.fn();
    render(
      <Modal
        isOpen
        onClose={onClose}
        title="Keyboard Trap Test"
        footer={
          <button type="button" data-testid="last-btn">
            Save
          </button>
        }
      >
        <input data-testid="first-input" />
      </Modal>,
    );

    const closeBtn = screen.getByLabelText('ปิดหน้าต่าง');
    const lastBtn = screen.getByTestId('last-btn');

    // Mock offsetParent so jsdom treats elements as visible focusables
    for (const el of [closeBtn, screen.getByTestId('first-input'), lastBtn]) {
      Object.defineProperty(el, 'offsetParent', { value: document.body, configurable: true });
    }

    lastBtn.focus();
    fireEvent.keyDown(window, { key: 'Tab' });
    expect(document.activeElement).toBe(closeBtn);

    fireEvent.keyDown(window, { key: 'Tab', shiftKey: true });
    expect(document.activeElement).toBe(lastBtn);

    fireEvent.keyDown(window, { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('maps RFC 9457 422 /items/0/documentRef errors inline per row in BatchEnqueueModal via MSW', async () => {
    server.use(
      http.post('/api/proxy/v1/document-jobs', () =>
        HttpResponse.json(
          {
            type: 'https://docs.smk-doc.local/errors/validation_failed',
            title: 'Validation Failed',
            status: 422,
            detail: 'Duplicate documentRef found in batch payload.',
            errorCode: 'VALIDATION_FAILED',
            errors: [
              {
                pointer: '/items/0/documentRef',
                code: 'DUPLICATE_REF',
                detail: 'รหัสอ้างอิงเอกสารซ้ำในรายการที่ 1',
              },
            ],
          },
          { status: 422, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    );

    const user = userEvent.setup();
    render(
      withProviders(
        <BatchEnqueueModal
          isOpen
          onClose={vi.fn()}
          onEnqueued={vi.fn()}
          templates={[
            {
              id: 'tpl-1',
              slug: 'invoice-th',
              name: 'ใบแจ้งหนี้',
              category: 'financial',
              publishedVersionNumber: 1,
              isActive: true,
              version: 1,
              createdAt: '2026-01-01T00:00:00Z',
              updatedAt: '2026-01-01T00:00:00Z',
            },
          ]}
        />,
      ),
    );

    await user.click(screen.getByRole('button', { name: /ส่งเข้าคิว/ }));

    await waitFor(() => {
      expect(screen.getByText('รหัสอ้างอิงเอกสารซ้ำในรายการที่ 1')).toBeInTheDocument();
    });
  });

  it('loads saved HTML source into Monaco, uploads Draft via POST /versions on save, and preserves buffer on 412', async () => {
    let capturedIfMatch: string | null = null;
    let postedToVersions = false;
    server.use(
      http.get('/api/proxy/v1/templates', () =>
        HttpResponse.json({
          data: [
            {
              id: 'tpl-1',
              slug: 'invoice-th',
              name: 'ใบแจ้งหนี้',
              category: 'financial',
              publishedVersionNumber: 1,
              isActive: true,
              version: 3,
              createdAt: '2026-01-01T00:00:00Z',
              updatedAt: '2026-01-01T00:00:00Z',
            },
          ],
          meta: { page: 1, pageSize: 100, totalCount: 1, totalPages: 1 },
        }),
      ),
      http.get('/api/proxy/v1/templates/tpl-1', () =>
        HttpResponse.json({
          data: {
            id: 'tpl-1',
            slug: 'invoice-th',
            name: 'ใบแจ้งหนี้',
            category: 'financial',
            publishedVersionNumber: 1,
            isActive: true,
            version: 3,
            createdAt: '2026-01-01T00:00:00Z',
            updatedAt: '2026-01-01T00:00:00Z',
            versions: [
              {
                id: 'ver-2',
                versionNumber: 2,
                format: 'Html',
                status: 'Draft',
                sha256Hex: 'abc',
                variableSchema: '{"type":"object"}',
                renderProfile: null,
                datasetBindings: [],
                publishedAt: null,
                createdAt: '2026-01-01T00:00:00Z',
              },
            ],
          },
        }),
      ),
      http.get(
        '/api/proxy/v1/templates/tpl-1/versions/2/source',
        () =>
          new HttpResponse('<h1>Saved Server HTML v2</h1>', {
            headers: { 'Content-Type': 'text/html; charset=utf-8' },
          }),
      ),
      http.post(
        '/api/proxy/v1/documents/preview',
        () =>
          new HttpResponse(new Blob(['%PDF-1.4'], { type: 'application/pdf' }), {
            headers: { 'Content-Type': 'application/pdf' },
          }),
      ),
      http.post('/api/proxy/v1/templates/tpl-1/versions', ({ request }) => {
        postedToVersions = true;
        capturedIfMatch = request.headers.get('If-Match');
        return HttpResponse.json(
          {
            type: 'https://docs.smk-doc.local/errors/precondition_failed',
            title: 'Precondition Failed',
            status: 412,
            detail: 'Template was modified by another author (expected v4).',
            errorCode: 'PRECONDITION_FAILED',
          },
          { status: 412, headers: { 'Content-Type': 'application/problem+json' } },
        );
      }),
    );

    const user = userEvent.setup();
    render(withProviders(<TemplateStudioView templateId="tpl-1" />));

    const editor = screen.getByTestId('mock-monaco-editor') as HTMLTextAreaElement;
    await waitFor(() => {
      expect(editor.value).toBe('<h1>Saved Server HTML v2</h1>');
    });

    fireEvent.change(editor, { target: { value: '<h1>Unsaved Draft Buffer</h1>' } });
    expect(editor.value).toBe('<h1>Unsaved Draft Buffer</h1>');

    await user.click(screen.getByRole('button', { name: /บันทึก \(If-Match\)/ }));

    await waitFor(() => {
      expect(
        screen.getByText('Template was modified by another author (expected v4).'),
      ).toBeInTheDocument();
    });
    expect(postedToVersions).toBe(true);
    expect(capturedIfMatch).toBe('"v3"');
    // Unsaved editor buffer MUST remain intact after 412 conflict!
    expect(editor.value).toBe('<h1>Unsaved Draft Buffer</h1>');
  });
});
