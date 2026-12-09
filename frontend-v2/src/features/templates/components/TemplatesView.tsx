'use client';

import { Code2, LayoutTemplate, Plus, Trash2, Upload } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Pagination } from '@/components/ui/Pagination';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { TemplateSummaryDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useTemplateMutations, useTemplates } from '../hooks/useTemplates';
import { quickCreateHtmlTemplateFormSchema } from '../schemas/template.schema';

const STARTER_HTML = `<!doctype html>
<html lang="th">
<head><meta charset="utf-8" /><style>body{font-family:'TH Sarabun New',sans-serif;letter-spacing:normal;padding:24px;}</style></head>
<body>
  <h1>เอกสารตัวอย่าง</h1>
  <p>เรียน {{ customerName }}</p>
</body>
</html>`;

export function TemplatesView() {
  const router = useRouter();
  const { toast } = useToast();

  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [createOpen, setCreateOpen] = useState(false);
  const [slug, setSlug] = useState('');
  const [name, setName] = useState('');
  const [category, setCategory] = useState('general');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [deleteTarget, setDeleteTarget] = useState<TemplateSummaryDto | null>(null);

  const listQuery = useTemplates({ search: search.trim() || undefined, page, pageSize: 20 });
  const { createMultipart, deleteTemplate } = useTemplateMutations();

  const handleQuickCreateHtml = async () => {
    setErrors({});
    const parsed = quickCreateHtmlTemplateFormSchema.safeParse({ slug, name, category });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }

    const fd = new FormData();
    fd.append('Slug', parsed.data.slug);
    fd.append('Name', parsed.data.name);
    if (parsed.data.category) fd.append('Category', parsed.data.category);
    fd.append('File', new File([STARTER_HTML], `${parsed.data.slug}.html`, { type: 'text/html' }));

    try {
      const res = await createMultipart.mutateAsync(fd);
      toast('สร้างแม่แบบ HTML ใหม่สำเร็จ', 'success');
      setCreateOpen(false);
      router.push(`/templates/${res.data.id}`);
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'สร้างแม่แบบไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<TemplateSummaryDto>[] = [
    {
      header: 'แม่แบบ (Template)',
      accessor: (t) => (
        <div>
          <p className="font-semibold text-textPrimary">{t.name}</p>
          <p className="text-[11px] font-mono text-textMuted">{t.slug}</p>
        </div>
      ),
    },
    {
      header: 'หมวดหมู่',
      accessor: (t) => <Badge variant="neutral">{t.category || 'general'}</Badge>,
    },
    {
      header: 'รุ่นที่เผยแพร่',
      accessor: (t) =>
        t.publishedVersionNumber ? (
          <Badge variant="success">Published v{t.publishedVersionNumber}</Badge>
        ) : (
          <Badge variant="warning">Draft Only</Badge>
        ),
    },
    {
      header: 'สถานะ',
      accessor: (t) => (
        <Badge variant={t.isActive ? 'success' : 'error'}>
          {t.isActive ? 'Active' : 'Inactive'}
        </Badge>
      ),
    },
    {
      header: 'อัปเดตล่าสุด',
      accessor: (t) => <span className="font-mono text-[11px]">{formatDateTime(t.updatedAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (t) => (
        <div className="inline-flex items-center gap-1">
          <Button
            size="sm"
            variant="outline"
            icon={Code2}
            onClick={() => router.push(`/templates/${t.id}`)}
          >
            เปิด Studio
          </Button>
          <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleteTarget(t)}>
            ลบ
          </Button>
        </div>
      ),
    },
  ];

  const meta = listQuery.data?.meta;

  return (
    <div className="space-y-4">
      <PageHeader
        title="แม่แบบเอกสารทั้งหมด (Templates)"
        description="จัดการแม่แบบ HTML, DOCX และ XLSX ขององค์กร พร้อมควบคุมรุ่นและการเผยแพร่"
        icon={LayoutTemplate}
        actions={
          <div className="flex items-center gap-2">
            <Button
              size="sm"
              variant="outline"
              icon={Upload}
              onClick={() => router.push('/templates/upload')}
            >
              อัปโหลดไฟล์ (Staged AST)
            </Button>
            <Button size="sm" icon={Plus} onClick={() => setCreateOpen(true)}>
              สร้างแม่แบบ HTML
            </Button>
          </div>
        }
      />

      <div className="max-w-sm">
        <Input
          placeholder="ค้นหาชื่อหรือ slug แม่แบบ..."
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
        />
      </div>

      <Table
        columns={columns}
        data={listQuery.data?.data ?? []}
        keyExtractor={(t) => t.id}
        loading={listQuery.isLoading}
        emptyMessage="ยังไม่มีแม่แบบเอกสารในองค์กรนี้"
      />

      {meta && meta.totalPages > 1 && (
        <Pagination
          page={meta.page}
          totalPages={meta.totalPages}
          total={meta.totalCount}
          onPageChange={setPage}
        />
      )}

      <Modal
        isOpen={createOpen}
        onClose={() => setCreateOpen(false)}
        title="สร้างแม่แบบ HTML ใหม่"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setCreateOpen(false)}>
              ยกเลิก
            </Button>
            <Button
              size="sm"
              loading={createMultipart.isPending}
              onClick={() => void handleQuickCreateHtml()}
            >
              สร้างและเปิด Studio
            </Button>
          </>
        }
      >
        <div className="space-y-3">
          <Input
            label="Slug"
            placeholder="invoice-standard"
            value={slug}
            onChange={(e) => setSlug(e.target.value)}
            error={errors.slug}
          />
          <Input
            label="ชื่อแม่แบบ"
            placeholder="ใบแจ้งหนี้มาตรฐาน"
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={errors.name}
          />
          <Input label="หมวดหมู่" value={category} onChange={(e) => setCategory(e.target.value)} />
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(deleteTarget)}
        onClose={() => setDeleteTarget(null)}
        onConfirm={async () => {
          if (!deleteTarget) return;
          try {
            await deleteTemplate.mutateAsync(deleteTarget.id);
            toast(`ลบแม่แบบ "${deleteTarget.name}" สำเร็จ`, 'success');
            setDeleteTarget(null);
          } catch (err) {
            toast(extractErrorMessage(err, 'ลบแม่แบบไม่สำเร็จ'), 'error');
          }
        }}
        title="ยืนยันการลบแม่แบบ"
        message={`ต้องการลบแม่แบบ "${deleteTarget?.name ?? ''}" ใช่หรือไม่?`}
        confirmLabel="ลบแม่แบบ"
        variant="danger"
      />
    </div>
  );
}
