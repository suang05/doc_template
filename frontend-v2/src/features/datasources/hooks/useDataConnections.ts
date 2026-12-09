'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import type { CreateDataConnectionRequest, UpdateDataConnectionRequest } from '@/lib/api/types';
import { dataConnectionsApi } from '../api/dataconnections.api';

export function useDataConnections() {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'data-connections'],
    queryFn: () => dataConnectionsApi.list(),
    enabled: Boolean(tenantId),
  });
}

export function useDataConnectionMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () =>
    qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'data-connections'] });

  const createConnection = useMutation({
    mutationFn: (body: CreateDataConnectionRequest) => dataConnectionsApi.create(body),
    onSuccess: invalidate,
  });

  const updateConnection = useMutation({
    mutationFn: ({
      id,
      version,
      body,
    }: {
      id: string;
      version: number;
      body: UpdateDataConnectionRequest;
    }) => dataConnectionsApi.update(id, version, body),
    onSuccess: invalidate,
  });

  const testConnection = useMutation({
    mutationFn: (id: string) => dataConnectionsApi.test(id),
  });

  const deleteConnection = useMutation({
    mutationFn: (id: string) => dataConnectionsApi.remove(id),
    onSuccess: invalidate,
  });

  return { createConnection, updateConnection, testConnection, deleteConnection };
}
