'use client';

import { ArrowRight, CheckCircle2, FileUp, RotateCcw, Upload } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { CardBlock } from '@/components/ui/CardBlock';
import { Input } from '@/components/ui/Input';
import { PageHeader } from '@/components/ui/PageHeader';
import { Select } from '@/components/ui/Select';
import { useToast } from '@/components/ui/Toast';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { StagedTemplateDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { useTemplateMutations, useTemplates } from '../hooks/useTemplates';

export function UploadTemplateView() {
  const router = useRouter();
  const { toast } = useToast();
  const { stageUpload, commitStaged } = useTemplateMutations();
  const templatesQuery = useTemplates({ page: 1, pageSize: 100 });

  const [staged, setStaged] = useState<StagedTemplateDto | null>(null);
  const [mode, setMode] = useState<'new' | 'version'>('new');
  const [targetTemplateId, setTargetTemplateId] = useState('');
  const [slug, setSlug] = useState('');
  const [name, setName] = useState('');
  const [category, setCategory] = useState('general');
  const [variableSchema, setVariableSchema] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [expiredError, setExpiredError] = useState<string | null>(null);

  const handleFileSelected = async (file: File | null) => {
    if (!file) return;
    setErrors({});
    setExpiredError(null);
    const fd = new FormData();
    fd.append('File', file);

    try {
      const res = await stageUpload.mutateAsync(fd);
      const data = res.data;
      setStaged(data);
      const baseSlug = data.fileName
        .replace(/\.[^.]+$/, '')
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-|-$/g, '');
      setSlug(baseSlug || 'template-new');
      setName(data.fileName.replace(/\.[^.]+$/, ''));
      setVariableSchema(data.suggestedVariableSchema ?? '{}');
      toast('วิเคราะห์ AST และดึงตัวแปรสำเร็จ', 'success');
    } catch (err) {
      toast(extractErrorMessage(err, 'อัปโหลดและวิเคราะห์ไฟล์ไม่สำเร็จ'), 'error');
    }
  };

  const existingTemplates = templatesQuery.data?.data ?? [];
  const effectiveTargetTemplateId = targetTemplateId || existingTemplates[0]?.id || '';

  const buildCommitBody = () => {
    const isNew = mode === 'new';
    return {
      targetTemplateId: isNew ? null : effectiveTargetTemplateId || null,
      slug: isNew ? slug.trim() : null,
      name: isNew ? name.trim() : null,
      category: isNew ? category.trim() || null : null,
      variableSchema: variableSchema.trim() || null,
    };
  };

  const handleCommit = async () => {
    if (!staged) return;
    setErrors({});
    setExpiredError(null);
    if (mode === 'version' && !effectiveTargetTemplateId) {
      toast('กรุณาเลือกแม่แบบปลายทางก่อนยืนยัน Commit', 'error');
      return;
    }

    try {
      const res = await commitStaged.mutateAsync({
        stagedId: staged.stagedId,
        body: buildCommitBody(),
      });
      toast('ยืนยันบันทึกแม่แบบเข้าสู่ระบบแล้ว', 'success');
      router.push(`/templates/${res.data.id}`);
    } catch (err) {
      if (err instanceof ApiError && err.status === 404) {
        setExpiredError('ไฟล์ Staging หมดอายุ (30 นาที) กรุณาอัปโหลดไฟล์ใหม่อีกครั้ง');
        setStaged(null);
        return;
      }
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'บันทึกแม่แบบไม่สำเร็จ'), 'error');
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader
        title="อัปโหลดแม่แบบ (Staged AST Inspection — Mode 1)"
        description="อัปโหลด .html, .docx หรือ .xlsx เพื่อตรวจ AST ตัวแปรและ JSON Schema อัตโนมัติก่อน Commit"
        icon={Upload}
        actions={
          staged ? (
            <Button size="sm" variant="outline" icon={RotateCcw} onClick={() => setStaged(null)}>
              เลือกไฟล์ใหม่
            </Button>
          ) : undefined
        }
      />

      {expiredError && (
        <div className="p-3 rounded-sm bg-amber-50 border border-amber-200 text-xs text-amber-900">
          {expiredError}
        </div>
      )}

      {!staged ? (
        <CardBlock title="ขั้นตอนที่ 1: เลือกไฟล์แม่แบบ (.html, .docx, .xlsx — สูงสุด 20 MB)">
          <label className="flex flex-col items-center justify-center border-2 border-dashed border-border rounded-sm p-10 cursor-pointer hover:border-primary/60 hover:bg-surfaceSubtle/50 transition-colors">
            <FileUp className="w-8 h-8 text-primary mb-2" />
            <span className="text-xs font-semibold text-textPrimary">
              {stageUpload.isPending
                ? 'กำลังอัปโหลดและวิเคราะห์ AST...'
                : 'คลิกเพื่อเลือกไฟล์แม่แบบ (.html, .docx, .xlsx)'}
            </span>
            <span className="text-[11px] text-textMuted mt-1">
              ระบบจะตรวจความปลอดภัย Scriban Sandbox และสกัดตัวแปรอัตโนมัติ (เก็บ Staging 30 นาที)
            </span>
            <input
              type="file"
              accept=".html,.htm,.docx,.xlsx"
              disabled={stageUpload.isPending}
              onChange={(e) => void handleFileSelected(e.target.files?.[0] ?? null)}
              className="hidden"
            />
          </label>
        </CardBlock>
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
          <CardBlock title="ขั้นตอนที่ 2: ผลการวิเคราะห์ AST & ตัวแปรที่พบ">
            <div className="space-y-3 text-xs">
              <div className="flex flex-wrap items-center gap-2">
                <CheckCircle2 className="w-4 h-4 text-emerald-600" />
                <span className="font-semibold text-textPrimary">{staged.fileName}</span>
                <Badge variant="neutral">{staged.format}</Badge>
                <span className="font-mono text-[11px] text-textMuted">
                  {(staged.fileSizeBytes / 1024).toFixed(1)} KB
                </span>
              </div>
              <p className="text-[11px] font-mono text-textMuted">
                หมดอายุ Staging: {formatDateTime(staged.expiresAt)}
              </p>

              <div className="space-y-1">
                <p className="font-semibold text-textSecondary">
                  ตัวแปรที่ตรวจพบ ({staged.discoveredVariables.length})
                </p>
                <div className="flex flex-wrap gap-1.5">
                  {staged.discoveredVariables.length === 0 ? (
                    <span className="text-textMuted">ไม่พบตัวแปรแบบ dynamic</span>
                  ) : (
                    staged.discoveredVariables.map((v) => (
                      <Badge key={v} variant="neutral">
                        {v}
                      </Badge>
                    ))
                  )}
                </div>
              </div>

              <div className="space-y-1">
                <label
                  htmlFor="staged-variable-schema"
                  className="block font-medium text-textSecondary"
                >
                  Suggested Variable JSON Schema (แก้ไขได้ก่อน Commit)
                </label>
                <textarea
                  id="staged-variable-schema"
                  rows={10}
                  value={variableSchema}
                  onChange={(e) => setVariableSchema(e.target.value)}
                  className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
                />
              </div>
            </div>
          </CardBlock>

          <CardBlock title="ขั้นตอนที่ 3: ยืนยันบันทึกแม่แบบ (:commit)">
            <div className="space-y-3">
              <Select
                label="รูปแบบการบันทึก"
                value={mode}
                onChange={(e) => setMode(e.target.value as 'new' | 'version')}
                options={[
                  { value: 'new', label: 'สร้างแม่แบบใหม่ (New Template)' },
                  { value: 'version', label: 'เพิ่มเป็นรุ่นร่างใหม่ในแม่แบบเดิม (New Draft Version)' },
                ]}
              />

              {mode === 'new' ? (
                <>
                  <Input
                    label="Template Slug"
                    value={slug}
                    onChange={(e) => setSlug(e.target.value)}
                    error={errors.slug}
                  />
                  <Input
                    label="ชื่อแม่แบบ"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    error={errors.name}
                  />
                  <Input
                    label="หมวดหมู่"
                    value={category}
                    onChange={(e) => setCategory(e.target.value)}
                  />
                </>
              ) : (
                <Select
                  label="แม่แบบปลายทาง"
                  value={effectiveTargetTemplateId}
                  onChange={(e) => setTargetTemplateId(e.target.value)}
                  options={existingTemplates.map((t) => ({
                    value: t.id,
                    label: `${t.name} (${t.slug})`,
                  }))}
                />
              )}

              <div className="pt-2 flex justify-end">
                <Button
                  size="sm"
                  icon={ArrowRight}
                  loading={commitStaged.isPending}
                  onClick={() => void handleCommit()}
                >
                  ยืนยัน Commit และเปิด Studio
                </Button>
              </div>
            </div>
          </CardBlock>
        </div>
      )}
    </div>
  );
}
