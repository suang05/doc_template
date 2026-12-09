import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type {
  ApiEnvelope,
  ApiKeySummaryDto,
  CreateApiKeyRequest,
  CreatedApiKeyDto,
} from '@/lib/api/types';

export const apiKeysApi = {
  list: () => apiClient<ApiEnvelope<ApiKeySummaryDto[]>>(buildTypedApiUrl('/api/v1/api-keys')),

  create: (body: CreateApiKeyRequest) =>
    apiClient<ApiEnvelope<CreatedApiKeyDto>>(buildTypedApiUrl('/api/v1/api-keys'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  revoke: (id: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/api-keys/{id}', { pathParams: { id } }), {
      method: 'DELETE',
    }),
};
