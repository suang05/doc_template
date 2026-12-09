'use client';

import { Plus, Trash2, Type } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { ConfirmModal } from '@/components/ui/ConfirmModal';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { Select } from '@/components/ui/Select';
import { type Column, Table } from '@/components/ui/Table';
import { useToast } from '@/components/ui/Toast';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import type { FontDto } from '@/lib/api/types';
import { formatDateTime } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { useFontMutations, useFonts } from '../hooks/useFonts';
import { fontUploadFormSchema } from '../schemas/font.schema';

export function FontsView() {
  const { toast } = useToast();
  const fontsQuery = useFonts();
  const { uploadFont, deleteFont } = useFontMutations();

  const [uploadOpen, setUploadOpen] = useState(false);
  const [slug, setSlug] = useState('');
  const [familyName, setFamilyName] = useState('');
  const [weight, setWeight] = useState('400');
  const [style, setStyle] = useState<'normal' | 'italic'>('normal');
  const [file, setFile] = useState<File | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [deleteTarget, setDeleteTarget] = useState<FontDto | null>(null);

  const handleUpload = async () => {
    setErrors({});
    const parsed = fontUploadFormSchema.safeParse({ slug, familyName, weight, style });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }
    if (!file) {
      setErrors({ file: 'กรุณาเลือกไฟล์ฟอนต์ (.ttf, .otf, .woff2)' });
      return;
    }

    const fd = new FormData();
    fd.append('Slug', parsed.data.slug);
    fd.append('FamilyName', parsed.data.familyName);
    fd.append('Weight', String(parsed.data.weight));
    fd.append('Style', parsed.data.style);
    fd.append('File', file);

    try {
      await uploadFont.mutateAsync(fd);
      toast('อัปโหลดฟอนต์องค์กรสำเร็จ', 'success');
      setUploadOpen(false);
      setSlug('');
      setFamilyName('');
      setWeight('400');
      setStyle('normal');
      setFile(null);
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'อัปโหลดฟอนต์ไม่สำเร็จ'), 'error');
    }
  };

  const handleDelete = async () => {
    if (!deleteTarget) return;
    try {
      await deleteFont.mutateAsync(deleteTarget.id);
      toast(`ลบฟอนต์ "${deleteTarget.familyName}" สำเร็จ`, 'success');
      setDeleteTarget(null);
    } catch (err) {
      toast(extractErrorMessage(err, 'ลบฟอนต์ไม่สำเร็จ'), 'error');
    }
  };

  const columns: Column<FontDto>[] = [
    {
      header: 'Font Family',
      accessor: (f) => (
        <div>
          <p className="font-semibold text-textPrimary">{f.familyName}</p>
          <p className="text-[11px] font-mono text-textMuted">{f.slug}</p>
        </div>
      ),
    },
    {
      header: 'รูปแบบ / น้ำหนัก',
      accessor: (f) => (
        <div className="flex items-center gap-1.5">
          <Badge variant="neutral">{f.fileExt}</Badge>
          <span className="font-mono text-[11px]">
            {f.weight} · {f.style}
          </span>
        </div>
      ),
    },
    {
      header: 'SHA-256',
      accessor: (f) => (
        <span className="font-mono text-[10px] text-textMuted">{f.sha256Hex.slice(0, 16)}…</span>
      ),
    },
    {
      header: 'อัปโหลดเมื่อ',
      accessor: (f) => <span className="font-mono text-[11px]">{formatDateTime(f.createdAt)}</span>,
    },
    {
      header: 'การจัดการ',
      align: 'right',
      accessor: (f) => (
        <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleteTarget(f)}>
          ลบ
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <PageHeader
        title="ฟอนต์องค์กร (Custom Fonts)"
        description="จัดการไฟล์ฟอนต์ (.ttf, .otf, .woff2) สำหรับฝังลงเอกสาร PDF/Gotenberg ขององค์กรนี้"
        icon={Type}
        actions={
          <Button size="sm" icon={Plus} onClick={() => setUploadOpen(true)}>
            อัปโหลดฟอนต์
          </Button>
        }
      />

      <Table
        columns={columns}
        data={fontsQuery.data?.data ?? []}
        keyExtractor={(f) => f.id}
        loading={fontsQuery.isLoading}
        emptyMessage="ยังไม่มีฟอนต์องค์กร (ระบบจะใช้ TH Sarabun / Noto Sans Thai มาตรฐาน)"
      />

      <Modal
        isOpen={uploadOpen}
        onClose={() => setUploadOpen(false)}
        title="อัปโหลดฟอนต์องค์กร (.ttf / .otf / .woff2)"
        footer={
          <>
            <Button variant="ghost" size="sm" onClick={() => setUploadOpen(false)}>
              ยกเลิก
            </Button>
            <Button size="sm" loading={uploadFont.isPending} onClick={() => void handleUpload()}>
              อัปโหลด
            </Button>
          </>
        }
      >
        <div className="space-y-3">
          <Input
            label="Slug"
            placeholder="thsarabun-regular"
            value={slug}
            onChange={(e) => setSlug(e.target.value)}
            error={errors.slug}
          />
          <Input
            label="Font Family Name"
            placeholder="TH Sarabun New"
            value={familyName}
            onChange={(e) => setFamilyName(e.target.value)}
            error={errors.familyName}
          />
          <div className="grid grid-cols-2 gap-3">
            <Input
              label="Weight (100-900)"
              type="number"
              value={weight}
              onChange={(e) => setWeight(e.target.value)}
              error={errors.weight}
            />
            <Select
              label="Style"
              value={style}
              onChange={(e) => setStyle(e.target.value as 'normal' | 'italic')}
              options={[
                { value: 'normal', label: 'Normal' },
                { value: 'italic', label: 'Italic' },
              ]}
            />
          </div>
          <div className="space-y-1">
            <label
              htmlFor="font-file-upload"
              className="block text-xs font-medium text-textSecondary"
            >
              ไฟล์ฟอนต์
            </label>
            <input
              id="font-file-upload"
              type="file"
              accept=".ttf,.otf,.woff2"
              onChange={(e) => setFile(e.target.files?.[0] ?? null)}
              className="block w-full text-xs text-textSecondary"
            />
            {errors.file && <p className="text-[11px] text-red-600">{errors.file}</p>}
          </div>
        </div>
      </Modal>

      <ConfirmModal
        isOpen={Boolean(deleteTarget)}
        onClose={() => setDeleteTarget(null)}
        onConfirm={() => void handleDelete()}
        title="ยืนยันการลบฟอนต์"
        message={`ต้องการลบฟอนต์ "${deleteTarget?.familyName ?? ''}" (${deleteTarget?.slug ?? ''}) ใช่หรือไม่?`}
        confirmLabel="ลบฟอนต์"
        variant="danger"
      />
    </div>
  );
}
