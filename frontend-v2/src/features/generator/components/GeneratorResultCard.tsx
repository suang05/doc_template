'use client';

import { CheckCircle2, Download } from 'lucide-react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { CardBlock } from '@/components/ui/CardBlock';
import { useToast } from '@/components/ui/Toast';
import { extractErrorMessage } from '@/lib/api/client';
import type { GenerateDocumentDto } from '@/lib/api/types';
import { downloadBlobFile } from '@/utils/download';
import { formatDateTime } from '@/utils/format';
import { documentsApi } from '../api/documents.api';
import { useDocumentVersions } from '../hooks/useDocumentGenerator';

interface GeneratorResultCardProps {
  result: GenerateDocumentDto;
}

export function GeneratorResultCard({ result }: GeneratorResultCardProps) {
  const { toast } = useToast();
  const versionsQuery = useDocumentVersions(result.id);

  const handleDownload = async (versionNumber?: number) => {
    try {
      const res = await documentsApi.download(result.id, versionNumber);
      const ext = result.outputFormat.toLowerCase();
      downloadBlobFile(
        res.blob,
        res.fileName ?? `${result.documentRef}-v${versionNumber ?? result.versionNumber}.${ext}`,
      );
    } catch (err) {
      toast(extractErrorMessage(err, 'ดาวน์โหลดเอกสารไม่สำเร็จ'), 'error');
    }
  };

  return (
    <CardBlock
      title="ผลลัพธ์เอกสาร (Pipeline A Committed)"
      action={
        <Button size="sm" icon={Download} onClick={() => void handleDownload()}>
          ดาวน์โหลด v{result.versionNumber}
        </Button>
      }
    >
      <div className="space-y-3 text-xs">
        <div className="flex flex-wrap items-center gap-2">
          <CheckCircle2 className="w-4 h-4 text-emerald-600" />
          <span className="font-mono font-semibold text-textPrimary">{result.documentRef}</span>
          <Badge variant="success">v{result.versionNumber}</Badge>
          <Badge variant="neutral">{result.outputFormat}</Badge>
          <span className="font-mono text-[11px] text-textMuted">
            {(result.fileSizeBytes / 1024).toFixed(1)} KB · {result.renderDurationMs} ms
          </span>
        </div>

        <p className="text-[11px] font-mono text-textMuted break-all">
          SHA-256: {result.sha256Hex}
        </p>

        {(versionsQuery.data?.data ?? []).length > 0 && (
          <div className="border-t border-border pt-2 space-y-1">
            <p className="text-[11px] font-semibold text-textSecondary">
              ประวัติรุ่นเอกสาร (Revisions)
            </p>
            {(versionsQuery.data?.data ?? []).map((v) => (
              <div
                key={v.id}
                className="flex items-center justify-between py-1 border-b border-border/50 last:border-b-0"
              >
                <span className="font-mono text-[11px]">
                  v{v.versionNumber} · {v.outputFormat} · {formatDateTime(v.createdAt)}
                </span>
                <Button
                  size="sm"
                  variant="ghost"
                  icon={Download}
                  onClick={() => void handleDownload(v.versionNumber)}
                >
                  โหลด
                </Button>
              </div>
            ))}
          </div>
        )}
      </div>
    </CardBlock>
  );
}
