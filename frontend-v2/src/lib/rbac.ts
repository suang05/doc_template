import type { NavigationItemId, TenantRole } from '@/constants/domain';

const ROLE_LEVEL: Record<TenantRole, number> = {
  Viewer: 1,
  Author: 2,
  Admin: 3,
};

export function normalizeTenantRole(role: string | null | undefined): TenantRole | null {
  if (!role) return null;
  if (role in ROLE_LEVEL) {
    return role as TenantRole;
  }
  return null;
}

const SUPER_ADMIN_ONLY_ITEMS: ReadonlySet<NavigationItemId> = new Set([
  'management-tenants',
  'management-users',
  'management-audit-logs',
]);

const NAV_MIN_ROLE: Record<NavigationItemId, TenantRole> = {
  'management-tenants': 'Admin',
  'management-users': 'Admin',
  'management-audit-logs': 'Admin',
  generator: 'Viewer',
  'document-jobs': 'Viewer',
  templates: 'Author',
  upload: 'Author',
  studio: 'Author',
  datasources: 'Author',
  fonts: 'Author',
  logs: 'Admin',
  'audit-logs': 'Admin',
  'api-keys': 'Admin',
  users: 'Admin',
  settings: 'Viewer',
};

export function isSuperAdmin(systemRole: string | null | undefined): boolean {
  return systemRole === 'SuperAdmin';
}

export function hasTenantRole(
  userRole: string | null | undefined,
  required: TenantRole,
  systemRole?: string | null,
): boolean {
  if (isSuperAdmin(systemRole)) return true;
  const normalized = normalizeTenantRole(userRole);
  if (!normalized) return false;
  return ROLE_LEVEL[normalized] >= ROLE_LEVEL[required];
}

export function canAccessNav(
  tenantRole: string | null | undefined,
  id: NavigationItemId,
  systemRole?: string | null,
): boolean {
  if (SUPER_ADMIN_ONLY_ITEMS.has(id)) {
    return isSuperAdmin(systemRole);
  }
  return hasTenantRole(tenantRole, NAV_MIN_ROLE[id], systemRole);
}
