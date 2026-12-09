import { apiClient, buildTypedApiUrl, formatIfMatch } from '@/lib/api/client';
import type {
  ApiEnvelope,
  ConnectivityCheckDto,
  CreateDataConnectionRequest,
  DataConnectionDto,
  UpdateDataConnectionRequest,
} from '@/lib/api/types';

export const dataConnectionsApi = {
  list: () =>
    apiClient<ApiEnvelope<DataConnectionDto[]>>(buildTypedApiUrl('/api/v1/data-connections')),

  create: (body: CreateDataConnectionRequest) =>
    apiClient<ApiEnvelope<DataConnectionDto>>(buildTypedApiUrl('/api/v1/data-connections'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  update: (id: string, version: number, body: UpdateDataConnectionRequest) =>
    apiClient<ApiEnvelope<DataConnectionDto>>(
      buildTypedApiUrl('/api/v1/data-connections/{id}', { pathParams: { id } }),
      {
        method: 'PUT',
        ifMatch: formatIfMatch(version),
        body: JSON.stringify(body),
      },
    ),

  test: (id: string) =>
    apiClient<ApiEnvelope<ConnectivityCheckDto>>(
      buildTypedApiUrl('/api/v1/data-connections/{id}:test', { pathParams: { id } }),
      { method: 'POST' },
    ),

  remove: (id: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/data-connections/{id}', { pathParams: { id } }), {
      method: 'DELETE',
    }),
};
