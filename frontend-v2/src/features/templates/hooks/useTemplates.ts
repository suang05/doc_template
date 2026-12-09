'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import type {
  CommitStagedTemplateRequest,
  PublishTemplateVersionRequest,
  RollbackTemplateVersionRequest,
  UpdateTemplateRequest,
  ValidateTemplatePayloadRequest,
} from '@/lib/api/types';
import { templatesApi } from '../api/templates.api';

export function useTemplates(params: {
  search?: string;
  category?: string;
  page: number;
  pageSize: number;
}) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'templates', params],
    queryFn: () => templatesApi.list(params),
    enabled: Boolean(tenantId),
  });
}

export function useTemplateDetail(templateId: string | null) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'template', templateId],
    queryFn: () => templatesApi.getById(templateId ?? ''),
    enabled: Boolean(tenantId && templateId),
  });
}

export function useTemplateVersionSource(
  templateId: string | null,
  versionNumber: number | null,
  enabled: boolean,
) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'template-source', templateId, versionNumber],
    queryFn: () => templatesApi.downloadVersionSource(templateId ?? '', versionNumber ?? 1),
    enabled: Boolean(tenantId && templateId && versionNumber && enabled),
  });
}

export function useTemplateMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidateAll = () => qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'templates'] });
  const invalidateOne = (id: string) => {
    void invalidateAll();
    void qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'template', id] });
    void qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'template-source', id] });
  };

  const createMultipart = useMutation({
    mutationFn: (formData: FormData) => templatesApi.createMultipart(formData),
    onSuccess: invalidateAll,
  });

  const updateTemplate = useMutation({
    mutationFn: ({
      id,
      version,
      body,
    }: {
      id: string;
      version: number;
      body: UpdateTemplateRequest;
    }) => templatesApi.update(id, version, body),
    onSuccess: (_data, vars) => invalidateOne(vars.id),
  });

  const uploadVersion = useMutation({
    mutationFn: ({ id, version, formData }: { id: string; version: number; formData: FormData }) =>
      templatesApi.uploadVersion(id, version, formData),
    onSuccess: (_data, vars) => invalidateOne(vars.id),
  });

  const publishVersion = useMutation({
    mutationFn: ({
      id,
      version,
      body,
    }: {
      id: string;
      version: number;
      body: PublishTemplateVersionRequest;
    }) => templatesApi.publish(id, version, body),
    onSuccess: (_data, vars) => invalidateOne(vars.id),
  });

  const rollbackVersion = useMutation({
    mutationFn: ({
      id,
      version,
      body,
    }: {
      id: string;
      version: number;
      body: RollbackTemplateVersionRequest;
    }) => templatesApi.rollback(id, version, body),
    onSuccess: (_data, vars) => invalidateOne(vars.id),
  });

  const deactivateTemplate = useMutation({
    mutationFn: (id: string) => templatesApi.deactivate(id),
    onSuccess: (_data, id) => invalidateOne(id),
  });

  const deleteTemplate = useMutation({
    mutationFn: (id: string) => templatesApi.remove(id),
    onSuccess: invalidateAll,
  });

  const validatePayload = useMutation({
    mutationFn: ({ id, body }: { id: string; body: ValidateTemplatePayloadRequest }) =>
      templatesApi.validatePayload(id, body),
  });

  const stageUpload = useMutation({
    mutationFn: (formData: FormData) => templatesApi.stageUpload(formData),
  });

  const commitStaged = useMutation({
    mutationFn: ({ stagedId, body }: { stagedId: string; body: CommitStagedTemplateRequest }) =>
      templatesApi.commitStaged(stagedId, body),
    onSuccess: invalidateAll,
  });

  return {
    createMultipart,
    updateTemplate,
    uploadVersion,
    publishVersion,
    rollbackVersion,
    deactivateTemplate,
    deleteTemplate,
    validatePayload,
    stageUpload,
    commitStaged,
  };
}
