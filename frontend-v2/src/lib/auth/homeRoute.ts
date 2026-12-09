export type AppHomeRoute = '/management/tenants' | '/templates' | '/generator' | '/logs';

export interface HomeRouteIdentity {
  systemRole?: string | null;
  tenantRole?: string | null;
  tenantId?: string | null;
}

/**
 * Resolves the role-appropriate default route:
 * - SuperAdmin (without active support tenant) -> Control Plane (/management/tenants)
 * - Tenant Admin / Author -> Template Catalog (/templates)
 * - Tenant Viewer -> Document Generator (/generator)
 */
export function resolveHomeRoute(identity: HomeRouteIdentity): AppHomeRoute {
  if (identity.systemRole === 'SuperAdmin' && !identity.tenantId) {
    return '/management/tenants';
  }
  if (identity.tenantRole === 'Admin' || identity.tenantRole === 'Author') {
    return '/templates';
  }
  if (identity.systemRole === 'SuperAdmin') {
    return '/templates';
  }
  return '/generator';
}
