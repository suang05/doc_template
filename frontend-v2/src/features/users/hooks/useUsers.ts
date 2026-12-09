'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import type { AddTenantUserRequest } from '@/lib/api/types';
import { usersApi } from '../api/users.api';

export function useTenantUsers() {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'users'],
    queryFn: () => usersApi.list(),
    enabled: Boolean(tenantId),
  });
}

export function useTenantUserMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'users'] });

  const addUser = useMutation({
    mutationFn: (body: AddTenantUserRequest) => usersApi.add(body),
    onSuccess: invalidate,
  });

  const removeUser = useMutation({
    mutationFn: (userId: string) => usersApi.remove(userId),
    onSuccess: invalidate,
  });

  return { addUser, removeUser };
}
