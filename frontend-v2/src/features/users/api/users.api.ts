import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type { AddTenantUserRequest, ApiEnvelope, TenantMemberDto } from '@/lib/api/types';

export const usersApi = {
  list: () => apiClient<ApiEnvelope<TenantMemberDto[]>>(buildTypedApiUrl('/api/v1/users')),

  add: (body: AddTenantUserRequest) =>
    apiClient<ApiEnvelope<TenantMemberDto>>(buildTypedApiUrl('/api/v1/users'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  remove: (userId: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/users/{id}', { pathParams: { id: userId } }), {
      method: 'DELETE',
    }),
};
