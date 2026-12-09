import { apiClient, apiClientBlob, buildTypedApiUrl } from '@/lib/api/client';
import type {
  ApiEnvelope,
  DocumentVersionDto,
  GenerateDocumentDto,
  GenerateDocumentRequest,
  PreviewDocumentRequest,
} from '@/lib/api/types';

export const documentsApi = {
  generate: (body: GenerateDocumentRequest, idempotencyKey: string) =>
    apiClient<ApiEnvelope<GenerateDocumentDto>>(buildTypedApiUrl('/api/v1/documents'), {
      method: 'POST',
      idempotencyKey,
      body: JSON.stringify(body),
    }),

  preview: (body: PreviewDocumentRequest, signal?: AbortSignal) =>
    apiClientBlob(buildTypedApiUrl('/api/v1/documents/preview'), {
      method: 'POST',
      body: JSON.stringify(body),
      signal,
    }),

  listVersions: (documentId: string) =>
    apiClient<ApiEnvelope<DocumentVersionDto[]>>(
      buildTypedApiUrl('/api/v1/documents/{id}/versions', { pathParams: { id: documentId } }),
    ),

  download: (documentId: string, versionNumber?: number) =>
    apiClientBlob(
      buildTypedApiUrl('/api/v1/documents/{id}/download', {
        pathParams: { id: documentId },
        query: versionNumber ? { versionNumber } : undefined,
      }),
    ),
};
