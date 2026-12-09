'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ACTIVE_JOB_STATUSES } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import type { EnqueueDocumentJobRequest } from '@/lib/api/types';
import { jobsApi } from '../api/jobs.api';

export function useDocumentJobs(params: { status?: string; cursor?: string; limit: number }) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'document-jobs', params],
    queryFn: () => jobsApi.list(params),
    enabled: Boolean(tenantId),
    refetchInterval: (query) => {
      const items = query.state.data?.data ?? [];
      return items.some((j) => ACTIVE_JOB_STATUSES.has(j.status)) ? 2000 : false;
    },
  });
}

export function useDocumentJobDetail(jobId: string | null) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'document-job', jobId],
    queryFn: () => jobsApi.getById(jobId ?? ''),
    enabled: Boolean(tenantId && jobId),
    refetchInterval: (query) => {
      const status = query.state.data?.data?.status;
      return status && ACTIVE_JOB_STATUSES.has(status) ? 2000 : false;
    },
  });
}

export function useDocumentJobMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () =>
    qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'document-jobs'] });

  const enqueueJob = useMutation({
    mutationFn: ({
      body,
      idempotencyKey,
    }: {
      body: EnqueueDocumentJobRequest;
      idempotencyKey: string;
    }) => jobsApi.enqueue(body, idempotencyKey),
    onSuccess: invalidate,
  });

  const cancelJob = useMutation({
    mutationFn: (id: string) => jobsApi.cancel(id),
    onSuccess: (_data, id) => {
      void invalidate();
      void qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'document-job', id] });
    },
  });

  const retryJob = useMutation({
    mutationFn: (id: string) => jobsApi.retry(id),
    onSuccess: (_data, id) => {
      void invalidate();
      void qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'document-job', id] });
    },
  });

  return { enqueueJob, cancelJob, retryJob };
}
