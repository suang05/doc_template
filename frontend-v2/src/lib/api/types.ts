import type { components, paths } from './schema';

type SchemaOf<Name extends keyof components['schemas']> = components['schemas'][Name];

export type OpenApiPath = keyof paths;

export type PathQueryParams<P extends OpenApiPath, M extends keyof paths[P]> = paths[P][M] extends {
  parameters: { query?: infer Q };
}
  ? Q
  : never;

export interface ApiEnvelope<T> {
  data: T;
}

export interface PagedEnvelope<T> {
  data: T[];
  meta: SchemaOf<'PaginationMeta'>;
}

export interface CursorPagedEnvelope<T> {
  data: T[];
  meta: SchemaOf<'CursorPaginationMeta'>;
}

export interface ResourceWithETag<T> {
  data: T;
  etag: string | null;
  headers: Headers;
}

// Identity & Auth
export type LoginRequest = SchemaOf<'LoginRequest'>;
export type AuthTokensDto = SchemaOf<'AuthTokensDto'>;
export type UserTenantMembershipDto = SchemaOf<'UserTenantMembershipDto'>;
export type UserSummaryDto = SchemaOf<'UserSummaryDto'>;
export type CreateManagementUserRequest = SchemaOf<'CreateManagementUserRequest'>;
export type TenantMemberDto = SchemaOf<'TenantMemberDto'>;
export type AddTenantUserRequest = SchemaOf<'AddTenantUserRequest'>;
export type ApiKeySummaryDto = SchemaOf<'ApiKeySummaryDto'>;
export type CreateApiKeyRequest = SchemaOf<'CreateApiKeyRequest'>;
export type CreatedApiKeyDto = SchemaOf<'CreatedApiKeyDto'>;

// Tenancy & Audit
export type TenantSummaryDto = SchemaOf<'TenantSummaryDto'>;
export type TenantDto = SchemaOf<'TenantDto'>;
export type TenantQuotaDto = SchemaOf<'TenantQuotaDto'>;
export type CreateTenantRequest = SchemaOf<'CreateTenantRequest'>;
export type UpdateTenantRequest = SchemaOf<'UpdateTenantRequest'>;
export type TenantQuotaRequest = SchemaOf<'TenantQuotaRequest'>;
export type AuditLogDto = SchemaOf<'AuditLogDto'>;

// Authoring & Fonts
export type TemplateSummaryDto = SchemaOf<'TemplateSummaryDto'>;
export type TemplateDto = SchemaOf<'TemplateDto'>;
export type TemplateVersionDto = SchemaOf<'TemplateVersionDto'>;
export type UpdateTemplateRequest = SchemaOf<'UpdateTemplateRequest'>;
export type PublishTemplateVersionRequest = SchemaOf<'PublishTemplateVersionRequest'>;
export type RollbackTemplateVersionRequest = SchemaOf<'RollbackTemplateVersionRequest'>;
export type ValidateTemplatePayloadRequest = SchemaOf<'ValidateTemplatePayloadRequest'>;
export type PayloadValidationResultDto = SchemaOf<'PayloadValidationResultDto'>;
export type StagedTemplateDto = SchemaOf<'StagedTemplateDto'>;
export type CommitStagedTemplateRequest = SchemaOf<'CommitStagedTemplateRequest'>;
export type FontDto = SchemaOf<'FontDto'>;

// Integration
export type DataConnectionDto = SchemaOf<'DataConnectionDto'>;
export type CreateDataConnectionRequest = SchemaOf<'CreateDataConnectionRequest'>;
export type UpdateDataConnectionRequest = SchemaOf<'UpdateDataConnectionRequest'>;
export type ConnectivityCheckDto = SchemaOf<'ConnectivityCheckDto'>;
export type DatasetDto = SchemaOf<'DatasetDto'>;
export type CreateDatasetRequest = SchemaOf<'CreateDatasetRequest'>;
export type UpdateDatasetRequest = SchemaOf<'UpdateDatasetRequest'>;

// Rendering, Jobs & Health
export type GenerateDocumentRequest = SchemaOf<'GenerateDocumentRequest'>;
export type GenerateDocumentDto = SchemaOf<'GenerateDocumentDto'>;
export type PreviewDocumentRequest = SchemaOf<'PreviewDocumentRequest'>;
export type DocumentVersionDto = SchemaOf<'DocumentVersionDto'>;
export type EnqueueDocumentJobRequest = SchemaOf<'EnqueueDocumentJobRequest'>;
export type EnqueueDocumentJobItemRequest = SchemaOf<'EnqueueDocumentJobItemRequest'>;
export type DocumentJobStatusDto = SchemaOf<'DocumentJobStatusDto'>;
export type DocumentJobSummaryDto = SchemaOf<'DocumentJobSummaryDto'>;
export type DocumentJobDetailDto = SchemaOf<'DocumentJobDetailDto'>;
export type DocumentJobItemDto = SchemaOf<'DocumentJobItemDto'>;
export type GenerationLogSummaryDto = SchemaOf<'GenerationLogSummaryDto'>;
export type GenerationLogPayloadDto = SchemaOf<'GenerationLogPayloadDto'>;
export type HealthLiveResponse = SchemaOf<'HealthLiveResponse'>;
export type HealthReadyResponse = SchemaOf<'HealthReadyResponse'>;
