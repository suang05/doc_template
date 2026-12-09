import { describe, expect, it } from 'vitest';
import { createApiKeyFormSchema } from '@/features/apikeys/schemas/apikey.schema';
import { createDataConnectionFormSchema } from '@/features/datasources/schemas/dataconnection.schema';
import { datasetFormSchema } from '@/features/datasources/schemas/dataset.schema';
import { fontUploadFormSchema } from '@/features/fonts/schemas/font.schema';
import { enqueueBatchJobFormSchema } from '@/features/jobs/schemas/job.schema';
import {
  createManagementUserFormSchema,
  createTenantFormSchema,
  tenantQuotaFormSchema,
} from '@/features/management/schemas/management.schema';
import { quickCreateHtmlTemplateFormSchema } from '@/features/templates/schemas/template.schema';
import { addTenantUserFormSchema } from '@/features/users/schemas/users.schema';

describe('v2 Feature Zod Form Schemas', () => {
  it('validates Control-Plane tenant, quota, and management user schemas', () => {
    expect(createTenantFormSchema.safeParse({ slug: 'acme-corp', name: 'Acme Corp' }).success).toBe(
      true,
    );
    expect(createTenantFormSchema.safeParse({ slug: 'Bad Slug!', name: 'X' }).success).toBe(false);

    expect(
      tenantQuotaFormSchema.safeParse({
        maxTemplatesPerTenant: 50,
        maxDocumentsPerMonth: 1000,
        maxBatchItems: 200,
        maxStorageMb: 1024,
        retentionDays: 365,
      }).success,
    ).toBe(true);

    expect(
      createManagementUserFormSchema.safeParse({
        email: 'admin@smk.local',
        displayName: 'Platform Admin',
        password: 'StrongPassword123!',
        systemRole: 'SuperAdmin',
      }).success,
    ).toBe(true);
  });

  it('validates Data-Plane fonts, datasources, templates, jobs, api-keys, and users', () => {
    expect(
      fontUploadFormSchema.safeParse({
        slug: 'thsarabun-regular',
        familyName: 'TH Sarabun New',
        weight: 400,
        style: 'normal',
      }).success,
    ).toBe(true);

    expect(
      createDataConnectionFormSchema.safeParse({
        name: 'ERP ReadOnly',
        provider: 'PostgreSQL',
        connectionString: 'Host=db.internal;Database=erp;Username=ro',
      }).success,
    ).toBe(true);

    expect(
      datasetFormSchema.safeParse({
        dataConnectionId: '11111111-1111-4111-8111-111111111111',
        alias: 'invoice_rows',
        name: 'Invoice Rows',
        sqlQueryTemplate: 'SELECT * FROM invoices WHERE id = @id',
        cacheTtlSeconds: 60,
      }).success,
    ).toBe(true);

    expect(
      quickCreateHtmlTemplateFormSchema.safeParse({
        slug: 'invoice-th',
        name: 'ใบแจ้งหนี้',
        category: 'financial',
      }).success,
    ).toBe(true);

    expect(
      enqueueBatchJobFormSchema.safeParse({
        templateSlug: 'invoice-th',
        outputFormat: 'Pdf',
        bundleAsZip: true,
        items: [{ documentRef: 'INV-001', variablesJson: '{}' }],
      }).success,
    ).toBe(true);

    expect(
      createApiKeyFormSchema.safeParse({ name: 'ERP Client', scope: 'ReadWrite' }).success,
    ).toBe(true);

    expect(
      addTenantUserFormSchema.safeParse({ email: 'author@smk.local', tenantRole: 'Author' })
        .success,
    ).toBe(true);
  });
});
