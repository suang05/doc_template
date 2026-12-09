import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type {
  ApiEnvelope,
  AuditLogDto,
  CreateManagementUserRequest,
  CreateTenantRequest,
  CursorPagedEnvelope,
  PagedEnvelope,
  TenantDto,
  TenantQuotaDto,
  TenantQuotaRequest,
  TenantSummaryDto,
  UpdateTenantRequest,
  UserSummaryDto,
} from '@/lib/api/types';

export const managementApi = {
  listTenants: (params?: { search?: string; page?: number; pageSize?: number }) =>
    apiClient<PagedEnvelope<TenantSummaryDto>>(
      buildTypedApiUrl('/api/v1/management/tenants', { query: params }),
    ),

  getTenant: (id: string) =>
    apiClient<ApiEnvelope<TenantDto>>(
      buildTypedApiUrl('/api/v1/management/tenants/{id}', { pathParams: { id } }),
    ),

  createTenant: (body: CreateTenantRequest) =>
    apiClient<ApiEnvelope<TenantDto>>(buildTypedApiUrl('/api/v1/management/tenants'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  updateTenant: (id: string, body: UpdateTenantRequest) =>
    apiClient<ApiEnvelope<TenantDto>>(
      buildTypedApiUrl('/api/v1/management/tenants/{id}', { pathParams: { id } }),
      { method: 'PUT', body: JSON.stringify(body) },
    ),

  updateTenantQuotas: (id: string, body: TenantQuotaRequest) =>
    apiClient<ApiEnvelope<TenantQuotaDto>>(
      buildTypedApiUrl('/api/v1/management/tenants/{id}/quotas', { pathParams: { id } }),
      { method: 'PUT', body: JSON.stringify(body) },
    ),

  suspendTenant: (id: string) =>
    apiClient<ApiEnvelope<TenantDto>>(
      buildTypedApiUrl('/api/v1/management/tenants/{id}:suspend', { pathParams: { id } }),
      { method: 'POST' },
    ),

  activateTenant: (id: string) =>
    apiClient<ApiEnvelope<TenantDto>>(
      buildTypedApiUrl('/api/v1/management/tenants/{id}:activate', { pathParams: { id } }),
      { method: 'POST' },
    ),

  listUsers: (params?: { search?: string; page?: number; pageSize?: number }) =>
    apiClient<PagedEnvelope<UserSummaryDto>>(
      buildTypedApiUrl('/api/v1/management/users', { query: params }),
    ),

  createUser: (body: CreateManagementUserRequest) =>
    apiClient<ApiEnvelope<UserSummaryDto>>(buildTypedApiUrl('/api/v1/management/users'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  deactivateUser: (id: string) =>
    apiClient<ApiEnvelope<UserSummaryDto>>(
      buildTypedApiUrl('/api/v1/management/users/{id}:deactivate', { pathParams: { id } }),
      { method: 'POST' },
    ),

  activateUser: (id: string) =>
    apiClient<ApiEnvelope<UserSummaryDto>>(
      buildTypedApiUrl('/api/v1/management/users/{id}:activate', { pathParams: { id } }),
      { method: 'POST' },
    ),

  listAuditLogs: (params?: { tenantId?: string; cursor?: string; limit?: number }) =>
    apiClient<CursorPagedEnvelope<AuditLogDto>>(
      buildTypedApiUrl('/api/v1/management/audit-logs', { query: params }),
    ),
};
