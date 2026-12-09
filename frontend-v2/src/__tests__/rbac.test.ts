import { describe, expect, it } from 'vitest';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';
import { canAccessNav, hasTenantRole, isSuperAdmin, normalizeTenantRole } from '@/lib/rbac';

describe('SSoT RBAC Matrix & Home Route Resolution', () => {
  it('recognizes only canonical TenantRoles (Admin, Author, Viewer) and rejects legacy roles', () => {
    expect(normalizeTenantRole('Admin')).toBe('Admin');
    expect(normalizeTenantRole('Author')).toBe('Author');
    expect(normalizeTenantRole('Viewer')).toBe('Viewer');
    expect(normalizeTenantRole('Developer')).toBeNull();
    expect(normalizeTenantRole('BreakGlassAdmin')).toBeNull();
  });

  it('enforces Control-Plane SuperAdmin exclusivity and Data-Plane hierarchy', () => {
    expect(isSuperAdmin('SuperAdmin')).toBe(true);
    expect(isSuperAdmin('User')).toBe(false);

    expect(canAccessNav('Admin', 'management-tenants', 'User')).toBe(false);
    expect(canAccessNav(null, 'management-tenants', 'SuperAdmin')).toBe(true);

    expect(canAccessNav('Viewer', 'generator', 'User')).toBe(true);
    expect(canAccessNav('Viewer', 'templates', 'User')).toBe(false);
    expect(canAccessNav('Author', 'templates', 'User')).toBe(true);
    expect(canAccessNav('Author', 'fonts', 'User')).toBe(true);
    expect(canAccessNav('Author', 'api-keys', 'User')).toBe(false);
    expect(canAccessNav('Admin', 'api-keys', 'User')).toBe(true);
    expect(hasTenantRole(null, 'Admin', 'SuperAdmin')).toBe(true);
  });

  it('resolves role-appropriate home routes cleanly', () => {
    expect(resolveHomeRoute({ systemRole: 'SuperAdmin', tenantId: null, tenantRole: null })).toBe(
      '/management/tenants',
    );
    expect(resolveHomeRoute({ systemRole: 'User', tenantId: 't-1', tenantRole: 'Author' })).toBe(
      '/templates',
    );
    expect(resolveHomeRoute({ systemRole: 'User', tenantId: 't-1', tenantRole: 'Viewer' })).toBe(
      '/generator',
    );
  });
});
