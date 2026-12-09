import { apiClient, buildTypedApiUrl, formatIfMatch } from '@/lib/api/client';
import type {
  ApiEnvelope,
  CreateDatasetRequest,
  DatasetDto,
  UpdateDatasetRequest,
} from '@/lib/api/types';

export const datasetsApi = {
  list: () => apiClient<ApiEnvelope<DatasetDto[]>>(buildTypedApiUrl('/api/v1/datasets')),

  create: (body: CreateDatasetRequest) =>
    apiClient<ApiEnvelope<DatasetDto>>(buildTypedApiUrl('/api/v1/datasets'), {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  update: (id: string, version: number, body: UpdateDatasetRequest) =>
    apiClient<ApiEnvelope<DatasetDto>>(
      buildTypedApiUrl('/api/v1/datasets/{id}', { pathParams: { id } }),
      {
        method: 'PUT',
        ifMatch: formatIfMatch(version),
        body: JSON.stringify(body),
      },
    ),

  remove: (id: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/datasets/{id}', { pathParams: { id } }), {
      method: 'DELETE',
    }),
};
