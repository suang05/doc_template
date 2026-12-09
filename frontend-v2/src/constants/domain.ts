export const tenantRoles = ['Viewer', 'Author', 'Admin'] as const;
export type TenantRole = (typeof tenantRoles)[number];

export const systemRoles = ['User', 'SuperAdmin'] as const;
export type SystemRole = (typeof systemRoles)[number];

export const apiKeyScopes = ['ReadOnly', 'ReadWrite'] as const;
export type ApiKeyScope = (typeof apiKeyScopes)[number];

export const outputFormats = ['Pdf', 'Html', 'Docx', 'Xlsx', 'Csv'] as const;
export type OutputFormat = (typeof outputFormats)[number];

export const databaseProviders = ['PostgreSQL', 'SqlServer', 'MySQL', 'Oracle'] as const;
export type DatabaseProvider = (typeof databaseProviders)[number];

export const documentJobStatuses = [
  'Queued',
  'Running',
  'Succeeded',
  'PartiallySucceeded',
  'Failed',
  'Canceled',
] as const;

export const ACTIVE_JOB_STATUSES: ReadonlySet<string> = new Set(['Queued', 'Running']);

export type NavigationItemId =
  | 'management-tenants'
  | 'management-users'
  | 'management-audit-logs'
  | 'templates'
  | 'upload'
  | 'studio'
  | 'generator'
  | 'document-jobs'
  | 'datasources'
  | 'fonts'
  | 'api-keys'
  | 'users'
  | 'logs'
  | 'audit-logs'
  | 'settings';

export function isSuccessGenerationStatus(status: string | null | undefined): boolean {
  if (typeof status !== 'string') return false;
  const upper = status.toUpperCase();
  return upper === 'SUCCEEDED' || upper === 'SUCCESS';
}
