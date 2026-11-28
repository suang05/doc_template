import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { NextRequest } from 'next/server';

const mockReadSessionJwt = vi.hoisted(() => vi.fn());
const mockAttachSessionCookie = vi.hoisted(() => vi.fn().mockResolvedValue(true));

vi.mock('@/lib/auth/refreshCoordinator', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/auth/refreshCoordinator')>();
  return {
    ...actual,
    readSessionJwt: mockReadSessionJwt,
    attachSessionCookie: mockAttachSessionCookie,
  };
});

import { resolveHomeRoute } from '@/lib/auth/homeRoute';
import { navSections } from '@/components/layout/Sidebar';
import { commandSearchItems } from '@/components/layout/CommandPalette';
import { POST as switchActiveProject } from '@/app/api/auth/active-project/route';
import { ACTIVE_PROJECT_COOKIE, BACKEND_INTERNAL_URL } from '@/lib/auth/refreshCoordinator';

describe('Role-Aware Home Route (resolveHomeRoute)', () => {
  it('routes workspace-less SuperAdmin to /projects Control Plane', () => {
    expect(resolveHomeRoute({ systemRole: 'SuperAdmin', role: null, projectId: null })).toBe('/projects');
    expect(resolveHomeRoute({ systemRole: 'SuperAdmin', role: 'Admin', projectId: null })).toBe('/projects');
  });

  it('routes Admin, Developer, and Viewer to Application Support / Authoring / Generator homes', () => {
    expect(resolveHomeRoute({ systemRole: 'SuperAdmin', role: 'Admin', projectId: 'proj-1' })).toBe('/logs');
    expect(resolveHomeRoute({ systemRole: 'SuperAdmin', role: 'Developer', projectId: 'proj-1' })).toBe('/templates');
    expect(resolveHomeRoute({ systemRole: 'PortalUser', role: 'Admin', projectId: 'proj-1' })).toBe('/logs');
    expect(resolveHomeRoute({ systemRole: 'PortalUser', role: 'Developer', projectId: 'proj-1' })).toBe('/templates');
    expect(resolveHomeRoute({ systemRole: 'PortalUser', role: 'Viewer', projectId: 'proj-1' })).toBe('/generator');
    expect(resolveHomeRoute({ systemRole: 'PortalUser', role: null, projectId: 'proj-1' })).toBe('/generator');
  });
});

describe('Navigation IA & CommandPalette SSoT Parity', () => {
  it('keeps navSections and commandSearchItems strictly unique with zero duplicate mapping entries', () => {
    const navIds = navSections.flatMap((section) => section.items.map((item) => item.id));
    expect(new Set(navIds).size).toBe(navIds.length);

    const searchIds = commandSearchItems.map((item) => item.id);
    expect(new Set(searchIds).size).toBe(searchIds.length);
    expect(searchIds).toEqual(navIds);
    expect(searchIds.filter((id) => id === 'mapping')).toHaveLength(1);
  });
});

describe('POST /api/auth/active-project dynamic role sync', () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    mockReadSessionJwt.mockReset();
    mockAttachSessionCookie.mockClear();
  });

  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
  });

  it('syncs per-project role from GET /api/v1/auth/me when switching projects', async () => {
    const targetProjectId = '11111111-1111-4111-8111-111111111111';
    mockReadSessionJwt.mockResolvedValue({
      cookieName: 'authjs.session-token',
      token: {
        backendToken: 'jwt-access-1',
        systemRole: 'PortalUser',
        projectId: '00000000-0000-4000-8000-000000000000',
        role: 'Viewer',
      },
    });

    const fetchMock = vi.fn().mockResolvedValue(
      new Response(
        JSON.stringify({
          data: {
            accessibleProjects: [
              { id: targetProjectId, name: 'Target', slug: 'target', role: 'Developer' },
            ],
          },
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      ),
    );
    global.fetch = fetchMock;

    const req = new NextRequest('http://localhost:3001/api/auth/active-project', {
      method: 'POST',
      body: JSON.stringify({ projectId: targetProjectId }),
      headers: { 'Content-Type': 'application/json' },
    });

    const res = await switchActiveProject(req);
    expect(res.status).toBe(200);
    const body = (await res.json()) as { ok: boolean; projectId: string; role: string };
    expect(body).toEqual({ ok: true, projectId: targetProjectId, role: 'Developer' });

    expect(fetchMock).toHaveBeenCalledWith(
      `${BACKEND_INTERNAL_URL}/api/v1/auth/me`,
      expect.objectContaining({
        method: 'GET',
        headers: expect.objectContaining({
          Authorization: 'Bearer jwt-access-1',
          'Project-Id': targetProjectId,
        }),
      }),
    );

    expect(res.cookies.get(ACTIVE_PROJECT_COOKIE)?.value).toBe(targetProjectId);
    expect(mockAttachSessionCookie).toHaveBeenCalledWith(
      res,
      'authjs.session-token',
      expect.objectContaining({
        projectId: targetProjectId,
        role: 'Developer',
      }),
    );
  });

  it('normalizes BreakGlassAdmin to Admin on project switch', async () => {
    const targetProjectId = '22222222-2222-4222-8222-222222222222';
    mockReadSessionJwt.mockResolvedValue({
      cookieName: 'authjs.session-token',
      token: {
        backendToken: 'jwt-superadmin',
        systemRole: 'SuperAdmin',
        projectId: null,
        role: null,
      },
    });

    global.fetch = vi.fn().mockResolvedValue(
      new Response(
        JSON.stringify({
          data: {
            accessibleProjects: [
              { id: targetProjectId, name: 'Tenant B', slug: 'tenant-b', role: 'BreakGlassAdmin' },
            ],
          },
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      ),
    );

    const req = new NextRequest('http://localhost:3001/api/auth/active-project', {
      method: 'POST',
      body: JSON.stringify({ projectId: targetProjectId }),
      headers: { 'Content-Type': 'application/json' },
    });

    const res = await switchActiveProject(req);
    expect(res.status).toBe(200);
    const body = (await res.json()) as { role: string };
    expect(body.role).toBe('Admin');
    expect(mockAttachSessionCookie).toHaveBeenCalledWith(
      res,
      'authjs.session-token',
      expect.objectContaining({
        projectId: targetProjectId,
        role: 'Admin',
      }),
    );
  });

  it('rejects non-member project switches with 403 and leaves session cookie untouched', async () => {
    const targetProjectId = '33333333-3333-4333-8333-333333333333';
    mockReadSessionJwt.mockResolvedValue({
      cookieName: 'authjs.session-token',
      token: {
        backendToken: 'jwt-user',
        systemRole: 'PortalUser',
        projectId: '00000000-0000-4000-8000-000000000000',
        role: 'Admin',
      },
    });

    global.fetch = vi.fn().mockResolvedValue(
      new Response(
        JSON.stringify({
          data: {
            accessibleProjects: [
              { id: '00000000-0000-4000-8000-000000000000', name: 'Own', slug: 'own', role: 'Admin' },
            ],
          },
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      ),
    );

    const req = new NextRequest('http://localhost:3001/api/auth/active-project', {
      method: 'POST',
      body: JSON.stringify({ projectId: targetProjectId }),
      headers: { 'Content-Type': 'application/json' },
    });

    const res = await switchActiveProject(req);
    expect(res.status).toBe(403);
    expect(mockAttachSessionCookie).not.toHaveBeenCalled();
  });

  it('rejects non-UUID projectId with 400 validation error', async () => {
    mockReadSessionJwt.mockResolvedValue({
      cookieName: 'authjs.session-token',
      token: {
        backendToken: 'jwt-user',
        systemRole: 'PortalUser',
      },
    });

    const req = new NextRequest('http://localhost:3001/api/auth/active-project', {
      method: 'POST',
      body: JSON.stringify({ projectId: 'not-a-uuid' }),
      headers: { 'Content-Type': 'application/json' },
    });

    const res = await switchActiveProject(req);
    expect(res.status).toBe(400);
    expect(mockAttachSessionCookie).not.toHaveBeenCalled();
  });
});
