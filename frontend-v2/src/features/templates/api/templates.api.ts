import {
  apiClient,
  apiClientText,
  apiRequestWithMeta,
  buildTypedApiUrl,
  formatIfMatch,
} from '@/lib/api/client';
import type {
  ApiEnvelope,
  CommitStagedTemplateRequest,
  PagedEnvelope,
  PayloadValidationResultDto,
  PublishTemplateVersionRequest,
  RollbackTemplateVersionRequest,
  StagedTemplateDto,
  TemplateDto,
  TemplateSummaryDto,
  TemplateVersionDto,
  UpdateTemplateRequest,
  ValidateTemplatePayloadRequest,
} from '@/lib/api/types';

export const templatesApi = {
  list: (params?: { search?: string; category?: string; page?: number; pageSize?: number }) =>
    apiClient<PagedEnvelope<TemplateSummaryDto>>(
      buildTypedApiUrl('/api/v1/templates', { query: params }),
    ),

  getById: (id: string) =>
    apiRequestWithMeta<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}', { pathParams: { id } }),
    ),

  createMultipart: (formData: FormData) =>
    apiClient<ApiEnvelope<TemplateDto>>(buildTypedApiUrl('/api/v1/templates'), {
      method: 'POST',
      body: formData,
    }),

  update: (id: string, version: number, body: UpdateTemplateRequest) =>
    apiClient<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}', { pathParams: { id } }),
      {
        method: 'PUT',
        ifMatch: formatIfMatch(version),
        body: JSON.stringify(body),
      },
    ),

  downloadVersionSource: (id: string, versionNumber: number) =>
    apiClientText(
      buildTypedApiUrl('/api/v1/templates/{id}/versions/{versionNumber}/source', {
        pathParams: { id, versionNumber },
      }),
    ),

  uploadVersion: (id: string, version: number, formData: FormData) =>
    apiClient<ApiEnvelope<TemplateVersionDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}/versions', { pathParams: { id } }),
      {
        method: 'POST',
        ifMatch: formatIfMatch(version),
        body: formData,
      },
    ),

  publish: (id: string, version: number, body: PublishTemplateVersionRequest) =>
    apiClient<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}:publish', { pathParams: { id } }),
      {
        method: 'POST',
        ifMatch: formatIfMatch(version),
        body: JSON.stringify(body),
      },
    ),

  rollback: (id: string, version: number, body: RollbackTemplateVersionRequest) =>
    apiClient<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}:rollback', { pathParams: { id } }),
      {
        method: 'POST',
        ifMatch: formatIfMatch(version),
        body: JSON.stringify(body),
      },
    ),

  deactivate: (id: string) =>
    apiClient<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}:deactivate', { pathParams: { id } }),
      { method: 'POST' },
    ),

  remove: (id: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/templates/{id}', { pathParams: { id } }), {
      method: 'DELETE',
    }),

  validatePayload: (id: string, body: ValidateTemplatePayloadRequest) =>
    apiClient<ApiEnvelope<PayloadValidationResultDto>>(
      buildTypedApiUrl('/api/v1/templates/{id}/validate-payload', { pathParams: { id } }),
      {
        method: 'POST',
        body: JSON.stringify(body),
      },
    ),

  stageUpload: (formData: FormData) =>
    apiClient<ApiEnvelope<StagedTemplateDto>>(buildTypedApiUrl('/api/v1/staged-templates'), {
      method: 'POST',
      body: formData,
    }),

  commitStaged: (stagedId: string, body: CommitStagedTemplateRequest) =>
    apiClient<ApiEnvelope<TemplateDto>>(
      buildTypedApiUrl('/api/v1/staged-templates/{id}:commit', { pathParams: { id: stagedId } }),
      {
        method: 'POST',
        body: JSON.stringify(body),
      },
    ),
};
