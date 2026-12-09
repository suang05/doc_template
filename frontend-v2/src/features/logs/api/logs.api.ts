import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type {
  ApiEnvelope,
  AuditLogDto,
  CursorPagedEnvelope,
  GenerationLogPayloadDto,
  GenerationLogSummaryDto,
} from '@/lib/api/types';

export const logsApi = {
  listGenerationLogs: (params?: {
    templateSlug?: string;
    status?: string;
    cursor?: string;
    limit?: number;
  }) =>
    apiClient<CursorPagedEnvelope<GenerationLogSummaryDto>>(
      buildTypedApiUrl('/api/v1/logs', { query: params }),
    ),

  getGenerationLogPayload: (id: string) =>
    apiClient<ApiEnvelope<GenerationLogPayloadDto>>(
      buildTypedApiUrl('/api/v1/logs/{id}/payload', { pathParams: { id } }),
    ),

  listTenantAuditLogs: (params?: { cursor?: string; limit?: number }) =>
    apiClient<CursorPagedEnvelope<AuditLogDto>>(
      buildTypedApiUrl('/api/v1/audit-logs', { query: params }),
    ),
};
