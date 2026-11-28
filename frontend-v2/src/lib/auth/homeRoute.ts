export type AppHomeRoute = '/projects' | '/logs' | '/templates' | '/generator';

export interface HomeRouteIdentity {
  systemRole?: string | null;
  role?: string | null;
  projectId?: string | null;
}

/**
 * Resolves the role-appropriate default workspace route:
 * - Workspace-less SuperAdmin -> Control Plane (/projects)
 * - Project Admin / Application Support -> Support Overview & API Logs (/logs)
 * - Developer -> Template Library (/templates)
 * - Viewer / fallback -> Document Generator (/generator)
 */
export function resolveHomeRoute(identity: HomeRouteIdentity): AppHomeRoute {
  if (identity.systemRole === 'SuperAdmin' && !identity.projectId) {
    return '/projects';
  }
  if (identity.role === 'Admin') {
    return '/logs';
  }
  if (identity.role === 'Developer') {
    return '/templates';
  }
  return '/generator';
}
