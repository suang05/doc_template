import { apiClient, apiClientBlob, buildTypedApiUrl } from '@/lib/api/client';
import type {
  ApiEnvelope,
  CursorPagedEnvelope,
  DocumentJobDetailDto,
  DocumentJobStatusDto,
  DocumentJobSummaryDto,
  EnqueueDocumentJobRequest,
} from '@/lib/api/types';

export const jobsApi = {
  list: (params?: { status?: string; cursor?: string; limit?: number }) =>
    apiClient<CursorPagedEnvelope<DocumentJobSummaryDto>>(
      buildTypedApiUrl('/api/v1/document-jobs', { query: params }),
    ),

  getById: (id: string) =>
    apiClient<ApiEnvelope<DocumentJobDetailDto>>(
      buildTypedApiUrl('/api/v1/document-jobs/{id}', { pathParams: { id } }),
    ),

  enqueue: (body: EnqueueDocumentJobRequest, idempotencyKey: string) =>
    apiClient<ApiEnvelope<DocumentJobStatusDto>>(buildTypedApiUrl('/api/v1/document-jobs'), {
      method: 'POST',
      idempotencyKey,
      body: JSON.stringify(body),
    }),

  cancel: (id: string) =>
    apiClient<ApiEnvelope<DocumentJobStatusDto>>(
      buildTypedApiUrl('/api/v1/document-jobs/{id}:cancel', { pathParams: { id } }),
      { method: 'POST' },
    ),

  retry: (id: string) =>
    apiClient<ApiEnvelope<DocumentJobStatusDto>>(
      buildTypedApiUrl('/api/v1/document-jobs/{id}:retry', { pathParams: { id } }),
      { method: 'POST' },
    ),

  downloadArchive: (id: string) =>
    apiClientBlob(buildTypedApiUrl('/api/v1/document-jobs/{id}/archive', { pathParams: { id } })),
};
