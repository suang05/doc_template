'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import type { CreateApiKeyRequest } from '@/lib/api/types';
import { apiKeysApi } from '../api/apikeys.api';

export function useApiKeys() {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'api-keys'],
    queryFn: () => apiKeysApi.list(),
    enabled: Boolean(tenantId),
  });
}

export function useApiKeyMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'api-keys'] });

  const createKey = useMutation({
    mutationFn: (body: CreateApiKeyRequest) => apiKeysApi.create(body),
    onSuccess: invalidate,
  });

  const revokeKey = useMutation({
    mutationFn: (id: string) => apiKeysApi.revoke(id),
    onSuccess: invalidate,
  });

  return { createKey, revokeKey };
}
