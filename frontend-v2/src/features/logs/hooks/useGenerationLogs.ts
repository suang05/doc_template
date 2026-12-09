'use client';

import { useQuery } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import { logsApi } from '../api/logs.api';

export function useGenerationLogs(params: {
  templateSlug?: string;
  status?: string;
  cursor?: string;
  limit: number;
}) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'logs', params],
    queryFn: () => logsApi.listGenerationLogs(params),
    enabled: Boolean(tenantId),
  });
}

export function useGenerationLogPayload(logId: string | null) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'log-payload', logId],
    queryFn: () => logsApi.getGenerationLogPayload(logId ?? ''),
    enabled: Boolean(tenantId && logId),
  });
}

export function useTenantAuditLogs(params: { cursor?: string; limit: number }) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'audit-logs', params],
    queryFn: () => logsApi.listTenantAuditLogs(params),
    enabled: Boolean(tenantId),
  });
}
