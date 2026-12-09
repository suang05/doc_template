'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import type { CreateDatasetRequest, UpdateDatasetRequest } from '@/lib/api/types';
import { datasetsApi } from '../api/datasets.api';

export function useDatasets() {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'datasets'],
    queryFn: () => datasetsApi.list(),
    enabled: Boolean(tenantId),
  });
}

export function useDatasetMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'datasets'] });

  const createDataset = useMutation({
    mutationFn: (body: CreateDatasetRequest) => datasetsApi.create(body),
    onSuccess: invalidate,
  });

  const updateDataset = useMutation({
    mutationFn: ({
      id,
      version,
      body,
    }: {
      id: string;
      version: number;
      body: UpdateDatasetRequest;
    }) => datasetsApi.update(id, version, body),
    onSuccess: invalidate,
  });

  const deleteDataset = useMutation({
    mutationFn: (id: string) => datasetsApi.remove(id),
    onSuccess: invalidate,
  });

  return { createDataset, updateDataset, deleteDataset };
}
