'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type {
  CreateManagementUserRequest,
  CreateTenantRequest,
  TenantQuotaRequest,
  UpdateTenantRequest,
} from '@/lib/api/types';
import { managementApi } from '../api/management.api';

export function useManagementTenants(params: { search?: string; page: number; pageSize: number }) {
  return useQuery({
    queryKey: ['management', 'tenants', params],
    queryFn: () => managementApi.listTenants(params),
  });
}

export function useManagementTenantDetail(id: string | null) {
  return useQuery({
    queryKey: ['management', 'tenant', id],
    queryFn: () => managementApi.getTenant(id ?? ''),
    enabled: Boolean(id),
  });
}

export function useManagementTenantMutations() {
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['management', 'tenants'] });

  const createTenant = useMutation({
    mutationFn: (body: CreateTenantRequest) => managementApi.createTenant(body),
    onSuccess: invalidate,
  });

  const updateTenant = useMutation({
    mutationFn: ({ id, body }: { id: string; body: UpdateTenantRequest }) =>
      managementApi.updateTenant(id, body),
    onSuccess: (_data, vars) => {
      void invalidate();
      void qc.invalidateQueries({ queryKey: ['management', 'tenant', vars.id] });
    },
  });

  const updateQuotas = useMutation({
    mutationFn: ({ id, body }: { id: string; body: TenantQuotaRequest }) =>
      managementApi.updateTenantQuotas(id, body),
    onSuccess: (_data, vars) => {
      void invalidate();
      void qc.invalidateQueries({ queryKey: ['management', 'tenant', vars.id] });
    },
  });

  const suspendTenant = useMutation({
    mutationFn: (id: string) => managementApi.suspendTenant(id),
    onSuccess: invalidate,
  });

  const activateTenant = useMutation({
    mutationFn: (id: string) => managementApi.activateTenant(id),
    onSuccess: invalidate,
  });

  return { createTenant, updateTenant, updateQuotas, suspendTenant, activateTenant };
}

export function useManagementUsers(params: { search?: string; page: number; pageSize: number }) {
  return useQuery({
    queryKey: ['management', 'users', params],
    queryFn: () => managementApi.listUsers(params),
  });
}

export function useManagementUserMutations() {
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['management', 'users'] });

  const createUser = useMutation({
    mutationFn: (body: CreateManagementUserRequest) => managementApi.createUser(body),
    onSuccess: invalidate,
  });

  const deactivateUser = useMutation({
    mutationFn: (id: string) => managementApi.deactivateUser(id),
    onSuccess: invalidate,
  });

  const activateUser = useMutation({
    mutationFn: (id: string) => managementApi.activateUser(id),
    onSuccess: invalidate,
  });

  return { createUser, deactivateUser, activateUser };
}

export function useManagementAuditLogs(params: {
  tenantId?: string;
  cursor?: string;
  limit: number;
}) {
  return useQuery({
    queryKey: ['management', 'audit-logs', params],
    queryFn: () => managementApi.listAuditLogs(params),
  });
}
