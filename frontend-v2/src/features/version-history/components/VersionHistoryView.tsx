'use client';

import React, { useState } from 'react';
import dynamic from 'next/dynamic';
import {
  GitFork,
  History,
  RotateCcw,
  CheckCircle2,
  AlertTriangle,
  FileCode,
  FileText,
  Calendar,
  User,
  Download,
  Info,
} from 'lucide-react';
import { useVersionHistory } from '../hooks/useVersionHistory';
import { templatesApi } from '@/features/templates/api/templates.api';
import { extractErrorMessage } from '@/lib/api/client';
import { downloadBlobFile } from '@/utils/download';
import { PageHeader, Button, Select, Badge, EmptyState, ConflictBanner, ConfirmModal } from '@/components/ui';
import { formatThaiDate } from '@/utils/format';

const Editor = dynamic(
  () => import('@monaco-editor/react').then((mod) => mod.Editor),
  { ssr: false }
);

export interface VersionHistoryViewProps {
  initialTemplateId?: string;
}

export const VersionHistoryView: React.FC<VersionHistoryViewProps> = ({ initialTemplateId }) => {
  const {
    templates,
    templatesLoading,
    selectedTemplate,
    selectedTemplateId,
    setSelectedTemplateId,
    versions,
    selectedVersion,
    setSelectedVersion,
    currentHtml,
    loading,
    rollingBack,
    error,
    successMessage,
    conflict,
    clearConflict,
    handleRollback,
    refresh,
  } = useVersionHistory(initialTemplateId);

  const [confirmRollbackVersion, setConfirmRollbackVersion] = useState<number | null>(null);
  const [downloading, setDownloading] = useState(false);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const templateOptions = templates.map((t) => ({
    value: t.id,
    label: `${t.name} (${t.slug})`,
  }));

  const latestVersionNumber =
    versions.length > 0 ? Math.max(...versions.map((v) => v.version)) : null;
  const activeVersionObj = versions.find((v) => v.version === selectedVersion) ?? null;
  const isActiveLatest =
    activeVersionObj !== null &&
    latestVersionNumber !== null &&
    activeVersionObj.version === latestVersionNumber;

  const format = (selectedTemplate?.fileFormat || 'html').toLowerCase();
  const isHtmlTemplate = format === 'html';

  const handleDownloadCurrent = async () => {
    if (!selectedTemplate) return;
    setDownloading(true);
    setDownloadError(null);
    const fallbackExt = format === 'docx' || format === 'xlsx' ? format : 'html';
    try {
      const { blob, fileName } = await templatesApi.downloadTemplate(selectedTemplate.id);
      downloadBlobFile(blob, fileName || `${selectedTemplate.slug}.${fallbackExt}`);
    } catch (err: unknown) {
      setDownloadError(extractErrorMessage(err, 'ดาวน์โหลดไฟล์แม่แบบไม่สำเร็จ'));
    } finally {
      setDownloading(false);
    }
  };

  return (
    <div className="space-y-4">
      {/* Header */}
      <PageHeader
        title="ประวัติเวอร์ชันแม่แบบ (Template Revision Inspector)"
        description="ตรวจสอบประวัติการบันทึกแต่ละเวอร์ชัน ดาวน์โหลดไฟล์ต้นฉบับปัจจุบัน และย้อนคืนเวอร์ชันที่ต้องการ (Rollback)"
        icon={GitFork}
        iconColor="indigo"
        rightSlot={
          <div className="w-72">
            <Select
              options={templateOptions}
              value={selectedTemplateId}
              onChange={(e) => {
                setDownloadError(null);
                setSelectedTemplateId(e.target.value);
              }}
              disabled={templatesLoading}
            />
          </div>
        }
      />

      {successMessage && (
        <div className="p-3 bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs rounded-sm flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0 text-emerald-600" />
          <span>{successMessage}</span>
        </div>
      )}

      {(error || downloadError) && (
        <div className="p-3 bg-red-50 border border-red-200 text-red-700 text-xs rounded-sm flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0 text-red-500" />
          <span>{error ?? downloadError}</span>
        </div>
      )}

      <ConflictBanner
        conflict={conflict}
        onReload={async () => {
          clearConflict();
          await refresh();
        }}
        onDismiss={clearConflict}
      />

      {/* Main Split Layout: Left Timeline (30%), Right Revision Inspector (70%) */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 h-[calc(100vh-13rem)] min-h-[500px]">
        {/* Left Column: Revision Timeline */}
        <div className="lg:col-span-4 bg-surface border border-border rounded-md shadow-xs flex flex-col overflow-hidden">
          <div className="p-3 border-b border-border bg-surfaceSubtle flex items-center justify-between shrink-0">
            <span className="text-xs font-bold text-textPrimary flex items-center gap-1.5">
              <History className="w-3.5 h-3.5 text-primary" />
              ลำดับเวอร์ชัน ({versions.length})
            </span>
            {selectedTemplate && (
              <Badge
                format={
                  (selectedTemplate.fileFormat as 'html' | 'pdf' | 'docx' | 'xlsx') || 'html'
                }
                size="sm"
              >
                {(selectedTemplate.fileFormat || 'html').toUpperCase()}
              </Badge>
            )}
          </div>

          <div className="flex-1 overflow-y-auto p-2 space-y-1.5 custom-scrollbar">
            {loading ? (
              <div className="py-12 text-center text-xs text-textMuted flex items-center justify-center gap-2">
                <span className="w-3.5 h-3.5 border-2 border-primary border-t-transparent rounded-full animate-spin" />
                <span>กำลังโหลดประวัติ...</span>
              </div>
            ) : versions.length === 0 ? (
              <EmptyState
                title="ไม่พบประวัติเวอร์ชัน"
                description="แม่แบบนี้ยังไม่มีการบันทึกประวัติเพิ่มเติม"
              />
            ) : (
              versions.map((ver) => {
                const isSelected = selectedVersion === ver.version;
                const isLatest = ver.version === latestVersionNumber;

                return (
                  <div
                    key={ver.id}
                    onClick={() => setSelectedVersion(ver.version)}
                    className={`p-3 rounded-sm border transition-all cursor-pointer ${
                      isSelected
                        ? 'bg-sky-50/70 border-sky-300 shadow-xs'
                        : 'bg-surface border-border hover:bg-surfaceSubtle hover:border-slate-300'
                    }`}
                  >
                    <div className="flex items-center justify-between">
                      <div className="flex items-center gap-2">
                        <span className="font-mono font-bold text-xs text-sky-800 bg-sky-100 px-1.5 py-0.5 rounded-xs border border-sky-200">
                          v{ver.version}
                        </span>
                        {isLatest && (
                          <span className="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.2 rounded-xs border border-emerald-200">
                            ล่าสุด
                          </span>
                        )}
                      </div>

                      <span className="text-[10px] font-mono text-textMuted flex items-center gap-1">
                        <Calendar className="w-3 h-3" />
                        {formatThaiDate(ver.createdAt)}
                      </span>
                    </div>

                    <p className="text-xs text-textPrimary mt-2 font-medium line-clamp-2">
                      {ver.commitMessage || 'บันทึกการแก้ไขแม่แบบ'}
                    </p>

                    <div className="mt-2.5 pt-2 border-t border-border/60 flex items-center justify-between text-[10px] text-textMuted font-mono">
                      <span className="flex items-center gap-1">
                        <User className="w-3 h-3" />
                        {ver.createdBy || 'ระบบอัตโนมัติ'}
                      </span>
                      <span className="truncate max-w-[140px]" title={ver.storageKey}>
                        {ver.storageKey.split('/').pop()}
                      </span>
                    </div>
                  </div>
                );
              })
            )}
          </div>
        </div>

        {/* Right Column: Revision Inspector */}
        <div className="lg:col-span-8 bg-surface border border-border rounded-md shadow-xs flex flex-col overflow-hidden">
          <div className="p-3 border-b border-border bg-surfaceSubtle flex items-center justify-between flex-wrap gap-2 shrink-0">
            <div className="flex items-center gap-2 text-xs">
              {isHtmlTemplate ? (
                <FileCode className="w-4 h-4 text-primary" />
              ) : (
                <FileText className="w-4 h-4 text-primary" />
              )}
              <span className="font-semibold text-textPrimary">รายละเอียดเวอร์ชัน:</span>
              <span className="font-mono font-bold text-sky-700">
                {activeVersionObj ? `v${activeVersionObj.version}` : '—'}
              </span>
              {isActiveLatest && (
                <span className="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.5 rounded-xs border border-emerald-200">
                  เวอร์ชันล่าสุดที่ใช้งานอยู่
                </span>
              )}
            </div>

            <div className="flex items-center gap-2">
              {selectedTemplate && (
                <Button
                  variant="outline"
                  size="sm"
                  icon={Download}
                  loading={downloading}
                  onClick={() => void handleDownloadCurrent()}
                >
                  ดาวน์โหลดไฟล์ล่าสุด
                </Button>
              )}

              {activeVersionObj && (
                <Button
                  variant="outline"
                  size="sm"
                  icon={RotateCcw}
                  loading={rollingBack}
                  disabled={isActiveLatest || rollingBack}
                  title={
                    isActiveLatest
                      ? 'เวอร์ชันนี้เป็นเวอร์ชันล่าสุดที่ใช้งานอยู่แล้ว'
                      : `ย้อนกลับไปใช้สแนปช็อต v${activeVersionObj.version}`
                  }
                  onClick={() => setConfirmRollbackVersion(activeVersionObj.version)}
                >
                  {isActiveLatest
                    ? 'ใช้งาน v ปัจจุบันอยู่แล้ว'
                    : `ย้อนกลับเป็น v${activeVersionObj.version}`}
                </Button>
              )}
            </div>
          </div>

          {/* Revision Metadata Banner */}
          {activeVersionObj && (
            <div className="px-3.5 py-2.5 border-b border-border bg-canvas text-[11px] space-y-1.5 shrink-0">
              <div className="flex flex-wrap items-center justify-between gap-2 text-textSecondary">
                <span>
                  <strong className="text-textPrimary">บันทึกการแก้ไข:</strong>{' '}
                  {activeVersionObj.commitMessage || 'บันทึกการแก้ไขแม่แบบ'}
                </span>
                <span className="font-mono text-textMuted">
                  ผู้บันทึก: {activeVersionObj.createdBy || 'ระบบอัตโนมัติ'} ·{' '}
                  {formatThaiDate(activeVersionObj.createdAt)}
                </span>
              </div>

              <div className="font-mono text-[10px] text-textMuted break-all">
                Snapshot Key: {activeVersionObj.storageKey}
              </div>

              {!isActiveLatest && isHtmlTemplate && (
                <div className="flex items-start gap-1.5 pt-1 text-amber-800">
                  <Info className="w-3.5 h-3.5 shrink-0 mt-0.5 text-amber-600" />
                  <span>
                    ตัวแก้ไขด้านล่างแสดงโค้ด HTML ของเวอร์ชันล่าสุดที่เผยแพร่อยู่ (v{latestVersionNumber}) เพื่อใช้เทียบอ้างอิง ส่วนเนื้อหาสแนปช็อต v{activeVersionObj.version} ถูกจัดเก็บอยู่ใน Object Storage และสามารถสั่ง Rollback เพื่อนำกลับมาใช้งานได้ทันที
                  </span>
                </div>
              )}
            </div>
          )}

          {/* Inspector Canvas */}
          {!activeVersionObj ? (
            <div className="flex-1 flex items-center justify-center p-6">
              <EmptyState
                title="เลือกเวอร์ชันเพื่อตรวจสอบ"
                description="คลิกเลือกเวอร์ชันจากรายการด้านซ้ายเพื่อดูรายละเอียด Snapshot หรือสั่ง Rollback"
              />
            </div>
          ) : isHtmlTemplate ? (
            <div className="flex-1 min-h-0 flex flex-col">
              <div className="px-3 py-1.5 bg-zinc-900 border-b border-zinc-800 text-[11px] font-mono text-zinc-300 flex items-center justify-between shrink-0">
                <span>
                  {isActiveLatest
                    ? `Active Published HTML Source (v${activeVersionObj.version})`
                    : `Reference: Current Active HTML Source (v${latestVersionNumber ?? activeVersionObj.version})`}
                </span>
                <span className="text-zinc-500">Read-Only</span>
              </div>
              <div className="flex-1 min-h-0 bg-zinc-950">
                <Editor
                  value={currentHtml || ''}
                  language="html"
                  theme="vs-dark"
                  options={{
                    readOnly: true,
                    minimap: { enabled: false },
                    fontSize: 12,
                    scrollBeyondLastLine: false,
                    wordWrap: 'on',
                  }}
                  height="100%"
                />
              </div>
            </div>
          ) : (
            <div className="flex-1 flex flex-col items-center justify-center p-8 text-center bg-canvas">
              <div className="max-w-md space-y-3 bg-surface border border-border rounded-sm p-6 shadow-xs">
                <div className="w-10 h-10 mx-auto rounded-sm bg-sky-50 text-sky-600 flex items-center justify-center">
                  <FileText className="w-5 h-5" />
                </div>
                <h3 className="text-xs font-bold text-textPrimary">
                  แม่แบบรูปแบบ Office ({format.toUpperCase()}) เก็บเป็นไฟล์ไบนารี
                </h3>
                <p className="text-xs text-textSecondary leading-relaxed">
                  เวอร์ชัน v{activeVersionObj.version} ถูกเก็บไว้ใน Object Storage ที่{' '}
                  <span className="font-mono text-textPrimary break-all">
                    {activeVersionObj.storageKey}
                  </span>{' '}
                  จึงไม่สามารถแสดงเป็นซอร์สโค้ดข้อความได้ คุณสามารถดาวน์โหลดไฟล์เวอร์ชันล่าสุด หรือกด Rollback เพื่อย้อนกลับไปยังสแนปช็อตนี้ได้
                </p>
                {selectedTemplate && (
                  <div className="pt-2 flex items-center justify-center gap-2">
                    <Button
                      variant="primary"
                      size="sm"
                      icon={Download}
                      loading={downloading}
                      onClick={() => void handleDownloadCurrent()}
                    >
                      ดาวน์โหลดไฟล์ล่าสุด (.{format === 'xlsx' ? 'xlsx' : 'docx'})
                    </Button>
                  </div>
                )}
              </div>
            </div>
          )}
        </div>
      </div>

      <ConfirmModal
        isOpen={confirmRollbackVersion !== null}
        onClose={() => setConfirmRollbackVersion(null)}
        onConfirm={async () => {
          if (confirmRollbackVersion === null) return;
          await handleRollback(confirmRollbackVersion);
          setConfirmRollbackVersion(null);
        }}
        title="ยืนยันการย้อนเวอร์ชันแม่แบบ"
        message={`คุณต้องการย้อนกลับไปใช้แม่แบบเวอร์ชัน v${confirmRollbackVersion ?? ''} หรือไม่? การกระทำนี้จะสร้างเวอร์ชันใหม่ทับเวอร์ชันปัจจุบัน`}
        confirmLabel="ยืนยัน Rollback"
        variant="primary"
        loading={rollingBack}
      />
    </div>
  );
};

