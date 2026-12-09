'use client';

import { useQuery } from '@tanstack/react-query';
import { Activity, RefreshCw, Settings } from 'lucide-react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { CardBlock } from '@/components/ui/CardBlock';
import { PageHeader } from '@/components/ui/PageHeader';
import { useAuthContext } from '@/contexts/AuthContext';
import { healthApi } from '../api/health.api';

export function SettingsView() {
  const { user, tenantId, tenantName, tenantRole, systemRole } = useAuthContext();

  const liveQuery = useQuery({
    queryKey: ['health', 'live'],
    queryFn: () => healthApi.live(),
  });

  const readyQuery = useQuery({
    queryKey: ['health', 'ready'],
    queryFn: () => healthApi.ready(),
  });

  const refreshAll = () => {
    void liveQuery.refetch();
    void readyQuery.refetch();
  };

  return (
    <div className="space-y-4">
      <PageHeader
        title="สถานะระบบและเซสชัน (Settings & Health)"
        description="ตรวจสอบสถานะความพร้อมของ PostgreSQL, Redis, MinIO, Gotenberg และข้อมูล Session ปัจจุบัน"
        icon={Settings}
        actions={
          <Button size="sm" variant="outline" icon={RefreshCw} onClick={refreshAll}>
            ตรวจสอบใหม่
          </Button>
        }
      />

      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
        <CardBlock title="ข้อมูล Session ปัจจุบัน">
          <dl className="grid grid-cols-2 gap-y-2 text-xs">
            <dt className="text-textMuted">ผู้ใช้</dt>
            <dd className="font-medium text-textPrimary">{user?.displayName || '-'}</dd>
            <dt className="text-textMuted">อีเมล</dt>
            <dd className="font-mono text-textPrimary">{user?.email || '-'}</dd>
            <dt className="text-textMuted">System Role</dt>
            <dd>
              <Badge variant="neutral">{systemRole || 'User'}</Badge>
            </dd>
            <dt className="text-textMuted">องค์กรปัจจุบัน</dt>
            <dd className="font-medium text-textPrimary">{tenantName || tenantId || '-'}</dd>
            <dt className="text-textMuted">Tenant Role</dt>
            <dd>
              <Badge variant="neutral">{tenantRole || '-'}</Badge>
            </dd>
          </dl>
        </CardBlock>

        <CardBlock
          title="Backend Readiness Checks"
          action={
            <Badge
              variant={
                readyQuery.data?.status === 'Healthy'
                  ? 'success'
                  : readyQuery.isError
                    ? 'error'
                    : 'warning'
              }
            >
              {readyQuery.data?.status ?? (readyQuery.isLoading ? 'Checking...' : 'Degraded')}
            </Badge>
          }
        >
          <div className="space-y-2 text-xs">
            <div className="flex items-center justify-between border-b border-border pb-2">
              <span className="flex items-center gap-1.5 text-textSecondary">
                <Activity className="w-3.5 h-3.5 text-primary" />
                Liveness (`/health/live`)
              </span>
              <Badge variant={liveQuery.data?.status === 'Healthy' ? 'success' : 'error'}>
                {liveQuery.data?.status ?? 'Unknown'}
              </Badge>
            </div>
            {Object.entries(readyQuery.data?.checks ?? {}).map(([checkName, check]) => (
              <div
                key={checkName}
                className="flex items-center justify-between py-1 border-b border-border/50 last:border-b-0"
              >
                <span className="font-mono text-textPrimary">{checkName}</span>
                <div className="flex items-center gap-2">
                  <span className="font-mono text-[11px] text-textMuted">
                    {Math.round(check.durationMs)} ms
                  </span>
                  <Badge variant={check.status === 'Healthy' ? 'success' : 'error'}>
                    {check.status}
                  </Badge>
                </div>
              </div>
            ))}
          </div>
        </CardBlock>
      </div>
    </div>
  );
}
