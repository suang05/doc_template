'use client';

import React, { useMemo, useState } from 'react';
import Link from 'next/link';
import { useQuery } from '@tanstack/react-query';
import {
  ListOrdered,
  Search,
  AlertCircle,
  Eye,
  Clock,
  Download,
  CheckCircle2,
  AlertTriangle,
  Activity,
  Layers,
  History,
  RefreshCw,
} from 'lucide-react';
import {
  Badge,
  Button,
  Input,
  Toolbar,
  Table,
  Column,
  Pagination,
  Modal,
  CodeBlock,
  EmptyState,
  PageHeader,
  StatBlock,
  Toast,
} from '@/components/ui';
import { documentsApi } from '@/features/generator';
import { extractErrorMessage } from '@/lib/api/client';
import type { GenerationLogDto, LogMetricsDto, LogPayloadResultDto } from '@/lib/api/types';
import { isSuccessGenerationStatus } from '@/constants/domain';
import { downloadBlobFile } from '@/utils/download';
import { formatBytes, formatThaiDateTime } from '@/utils/format';
import type { DocumentFormat } from '@/tokens';
import { logsApi } from '../api/logs.api';
import { useGenerationLogs } from '../hooks/useGenerationLogs';

export const LogsView: React.FC = () => {
  const {
    logs,
    total,
    page,
    setPage,
    limit,
    appFilter,
    setAppFilter,
    loading,
    error,
    refresh,
  } = useGenerationLogs();

  const metricsQuery = useQuery<LogMetricsDto | null>({
    queryKey: ['logs', 'metrics'],
    queryFn: async () => {
      try {
        return await logsApi.getMetrics();
      } catch {
        return null;
      }
    },
  });

  const [errorsOnly, setErrorsOnly] = useState(false);
  const [inspectPayload, setInspectPayload] = useState<LogPayloadResultDto | null>(null);
  const [loadingPayloadId, setLoadingPayloadId] = useState<string | null>(null);
  const [selectedError, setSelectedError] = useState<string | null>(null);
  const [downloadingLogId, setDownloadingLogId] = useState<string | null>(null);
  const [toast, setToast] = useState<{ type: 'success' | 'error' | 'info'; message: string } | null>(
    null,
  );

  const visibleLogs = useMemo(
    () => (errorsOnly ? logs.filter((l) => !isSuccessGenerationStatus(l.status)) : logs),
    [errorsOnly, logs],
  );

  const metrics = metricsQuery.data;
  const slaRate =
    metrics && metrics.totalGenerations > 0
      ? Math.round((metrics.successfulGenerations / metrics.totalGenerations) * 1000) / 10
      : 100;

  const handleRefreshAll = async () => {
    await Promise.all([refresh(), metricsQuery.refetch()]);
  };

  const handleInspectPayload = async (logId: string) => {
    setLoadingPayloadId(logId);
    try {
      const payload = await logsApi.getPayload(logId);
      setInspectPayload(payload);
    } catch (err) {
      setToast({
        type: 'error',
        message: extractErrorMessage(err, 'ไม่สามารถโหลดข้อมูล Payload ได้'),
      });
    } finally {
      setLoadingPayloadId(null);
    }
  };

  const handleDownload = async (logId: string) => {
    setDownloadingLogId(logId);
    try {
      const { blob, fileName } = await documentsApi.downloadArtifactFileByLogId(logId);
      downloadBlobFile(blob, fileName || `artifact-${logId.slice(0, 8)}.pdf`);
    } catch (err) {
      setToast({
        type: 'error',
        message: extractErrorMessage(err, 'ไม่สามารถดาวน์โหลดเอกสารได้'),
      });
    } finally {
      setDownloadingLogId(null);
    }
  };

  const columns: Column<GenerationLogDto>[] = [
    {
      header: 'สถานะ',
      accessor: (item) => {
        const ok = isSuccessGenerationStatus(item.status);
        return (
          <Badge status={ok ? 'success' : 'failed'} dot size="sm">
            {ok ? 'สำเร็จ' : item.status || 'ล้มเหลว'}
          </Badge>
        );
      },
      align: 'center',
    },
    {
      header: 'แอปพลิเคชัน (Caller App)',
      accessor: (item) => (
        <div className="space-y-0.5">
          <span className="font-mono text-xs text-sky-700 bg-sky-50 px-2 py-0.5 rounded-sm border border-sky-200 inline-block">
            {item.callerApp || 'direct-portal'}
          </span>
          {(item.triggerSource || item.fileSizeBytes) && (
            <p className="text-[10px] font-mono text-textMuted">
              {[item.triggerSource, item.fileSizeBytes ? formatBytes(item.fileSizeBytes) : null]
                .filter(Boolean)
                .join(' · ')}
            </p>
          )}
        </div>
      ),
      align: 'center',
    },
    {
      header: 'รูปแบบ',
      accessor: (item) => (
        <Badge format={(item.outputFormat?.toLowerCase() || 'pdf') as DocumentFormat} size="sm">
          {(item.outputFormat || 'pdf').toUpperCase()}
        </Badge>
      ),
      align: 'center',
    },
    {
      header: 'ระยะเวลาประมวลผล',
      accessor: (item) => (
        <span className="text-[11px] font-mono text-textMuted flex items-center gap-1 justify-center">
          <Clock className="w-3 h-3" />
          <span>{item.durationMs || 0} ms</span>
        </span>
      ),
      align: 'center',
    },
    {
      header: 'วัน-เวลาที่สร้าง',
      accessor: (item) => (
        <span className="text-[11px] font-mono text-textMuted">
          {formatThaiDateTime(item.createdAt)}
        </span>
      ),
    },
    {
      header: 'รายละเอียด',
      accessor: (item) => (
        <div className="flex items-center justify-end gap-1">
          <Button
            variant="ghost"
            size="sm"
            icon={Eye}
            loading={loadingPayloadId === item.id}
            onClick={() => void handleInspectPayload(item.id)}
          >
            Payload
          </Button>

          {isSuccessGenerationStatus(item.status) && (
            <Button
              variant="outline"
              size="sm"
              icon={Download}
              loading={downloadingLogId === item.id}
              onClick={() => void handleDownload(item.id)}
            >
              ดาวน์โหลด
            </Button>
          )}

          {item.errorMsg && (
            <Button
              variant="ghost"
              size="sm"
              icon={AlertCircle}
              onClick={() => setSelectedError(item.errorMsg || '')}
              className="text-red-600 hover:text-red-700 hover:bg-red-50"
            >
              Error
            </Button>
          )}
        </div>
      ),
      align: 'right',
    },
  ];

  return (
    <div className="space-y-4">
      {toast && <Toast type={toast.type} message={toast.message} onClose={() => setToast(null)} />}

      <PageHeader
        title="Support Overview & ประวัติเรียกใช้ API (Generation Logs)"
        description="ตรวจสอบคำขอสร้างเอกสารจากระบบภายนอก วิเคราะห์ Error Trace และเปิดดู Request Payload Snapshot"
        icon={ListOrdered}
        iconColor="slate"
        rightSlot={
          <div className="flex items-center gap-2">
            <Link
              href="/jobs"
              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-sm border border-border bg-surface hover:bg-surfaceSubtle text-xs font-medium text-textPrimary transition-colors"
            >
              <Layers className="w-3.5 h-3.5 text-sky-600" />
              <span>คิวงาน (Jobs)</span>
            </Link>
            <Link
              href="/audit"
              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-sm border border-border bg-surface hover:bg-surfaceSubtle text-xs font-medium text-textPrimary transition-colors"
            >
              <History className="w-3.5 h-3.5 text-indigo-600" />
              <span>ค้นหา Document Ref</span>
            </Link>
          </div>
        }
      />

      {/* Support SLA Metrics Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
        <StatBlock
          label="คำขอทั้งหมดในโปรเจกต์"
          value={metrics ? metrics.totalGenerations.toLocaleString() : total.toLocaleString()}
          category="official"
          icon={Activity}
        />
        <StatBlock
          label="อัตราสำเร็จ (SLA)"
          value={`${slaRate}%`}
          category="financial"
          icon={CheckCircle2}
        />
        <StatBlock
          label="รายการล้มเหลว (Failures)"
          value={metrics ? metrics.failedGenerations.toLocaleString() : logs.filter((l) => !isSuccessGenerationStatus(l.status)).length}
          category="contract"
          icon={AlertTriangle}
        />
        <StatBlock
          label="เวลาประมวลผลเฉลี่ย"
          value={`${metrics ? Math.round(metrics.averageDurationMs) : 0} ms`}
          category="operations"
          icon={Clock}
        />
      </div>

      {error && (
        <div className="p-3 bg-red-50 border border-red-200 text-red-700 text-xs rounded-sm flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      <Toolbar
        leftSlot={
          <div className="flex items-center gap-2 flex-wrap">
            <div className="w-64">
              <Input
                placeholder="กรองตาม Caller App (เช่น sales-app)..."
                icon={Search}
                value={appFilter}
                onChange={(e) => {
                  setAppFilter(e.target.value);
                  setPage(1);
                }}
              />
            </div>
            <button
              type="button"
              onClick={() => setErrorsOnly((prev) => !prev)}
              aria-pressed={errorsOnly}
              className={`px-2.5 py-1.5 rounded-sm text-xs font-medium border transition-colors cursor-pointer flex items-center gap-1.5 ${
                errorsOnly
                  ? 'bg-red-50 border-red-300 text-red-700'
                  : 'bg-surface border-border text-textSecondary hover:bg-surfaceSubtle'
              }`}
            >
              <AlertCircle className="w-3.5 h-3.5" />
              <span>เฉพาะที่มี Error (หน้านี้)</span>
            </button>
          </div>
        }
        rightSlot={
          <Button
            variant="outline"
            size="sm"
            icon={RefreshCw}
            loading={loading || metricsQuery.isFetching}
            onClick={() => void handleRefreshAll()}
          >
            รีเฟรช
          </Button>
        }
      />

      {visibleLogs.length === 0 && !loading ? (
        <EmptyState
          icon={ListOrdered}
          title={errorsOnly ? 'ไม่พบรายการที่ล้มเหลวในหน้านี้' : 'ไม่พบประวัติการสร้างเอกสาร'}
          description={
            errorsOnly
              ? 'คำขอสร้างเอกสารในหน้าปัจจุบันทำงานสำเร็จทั้งหมด'
              : 'เมื่อมีคำขอสร้างเอกสารผ่าน API ระบบจะบันทึกประวัติการทำงานไว้ที่นี่โดยอัตโนมัติ'
          }
        />
      ) : (
        <div className="space-y-2">
          <Table columns={columns} data={visibleLogs} keyExtractor={(l) => l.id} loading={loading} />

          <Pagination
            currentPage={page}
            totalItems={total}
            limit={limit}
            onPageChange={setPage}
          />
        </div>
      )}

      <Modal
        isOpen={!!inspectPayload}
        onClose={() => setInspectPayload(null)}
        title="ชุดข้อมูลที่ส่งเข้ามา (Request Payload Snapshot)"
        maxWidth="lg"
      >
        <div className="space-y-2">
          {inspectPayload?.isOffloaded && (
            <p className="text-[11px] font-mono text-amber-700 bg-amber-50 border border-amber-200 px-2.5 py-1.5 rounded-sm">
              Offloaded payload resolved from object storage
            </p>
          )}
          {inspectPayload?.payloadJson ? (
            <CodeBlock
              code={(() => {
                try {
                  return JSON.stringify(JSON.parse(inspectPayload.payloadJson), null, 2);
                } catch {
                  return inspectPayload.payloadJson;
                }
              })()}
              language="json"
            />
          ) : (
            <p className="text-xs text-textMuted py-4 text-center">
              ไม่พบข้อมูล Payload สำหรับรายการนี้
            </p>
          )}
        </div>
      </Modal>

      <Modal
        isOpen={!!selectedError}
        onClose={() => setSelectedError(null)}
        title="รายละเอียดข้อผิดพลาด (Error Trace)"
        maxWidth="md"
      >
        <div className="p-3 bg-red-50 border border-red-200 rounded-sm text-red-900 text-xs font-mono whitespace-pre-wrap leading-relaxed">
          {selectedError}
        </div>
      </Modal>
    </div>
  );
};
