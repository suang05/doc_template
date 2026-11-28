'use client';

import React, { useState } from 'react';
import { usePathname, useRouter, useSearchParams } from 'next/navigation';
import {
  Search,
  Plus,
  Edit3,
  FileCode,
  GitFork,
  Play,
  FileText,
  Download,
  Trash2,
  Power,
  History,
  Copy,
  AlertCircle,
  RefreshCw,
  LayoutGrid,
  List,
} from 'lucide-react';
import { useTemplates } from '../hooks/useTemplates';
import { DocumentCategory, DocumentFormat, tokens } from '@/tokens';
import {
  Button,
  Badge,
  CardBlock,
  ConfirmModal,
  Modal,
  Input,
  Select,
  Toolbar,
  EmptyState,
  StatBlock,
  Dropdown,
  Table,
  Column,
  ConflictBanner,
  Toast,
} from '@/components/ui';
import { extractErrorMessage } from '@/lib/api/client';
import type { TemplateDto } from '@/lib/api/types';
import { useConflictRecovery } from '@/hooks/useConflictRecovery';
import { downloadBlobFile } from '@/utils/download';
import { formatThaiDate } from '@/utils/format';
import { toFieldErrorMap } from '@/utils/zod';
import { templatesApi } from '../api/templates.api';
import { getTemplateDatasets, saveTemplateDatasets } from '@/features/datasources/api/templateDatasets.api';
import { dtoToRow, rowToSaveItem } from '@/features/mapping/domain/mappingMapper';
import {
  CreateTemplateRequestSchema,
  UpdateTemplateRequestSchema,
} from '../schemas/template.schema';
import { CreateTemplateChoiceModal } from './CreateTemplateChoiceModal';

export interface TemplatesViewProps {
  onOpenStudio: (templateId: string) => void;
  onOpenMapping: (templateId: string) => void;
  onOpenGenerator: (templateSlug: string) => void;
  onOpenVersionHistory?: (templateId: string) => void;
  onNavigateUpload?: () => void;
}

export const TemplatesView: React.FC<TemplatesViewProps> = ({
  onOpenStudio,
  onOpenMapping,
  onOpenGenerator,
  onOpenVersionHistory,
  onNavigateUpload,
}) => {
  const {
    filteredTemplates,
    templates,
    loading,
    error,
    searchQuery,
    setSearchQuery,
    selectedCategory,
    setSelectedCategory,
    refresh,
    invalidate,
  } = useTemplates();

  const router = useRouter();
  const pathname = usePathname();
  const searchParams = useSearchParams();
  const { conflict, captureConflict, clearConflict } = useConflictRecovery();

  const [isChoiceModalOpen, setIsChoiceModalOpen] = useState(false);
  const [toggleStatusTarget, setToggleStatusTarget] = useState<{
    id: string;
    name: string;
    currentlyActive: boolean;
  } | null>(null);
  const [togglingStatus, setTogglingStatus] = useState(false);

  const [editTarget, setEditTarget] = useState<TemplateDto | null>(null);
  const [editName, setEditName] = useState('');
  const [editCategory, setEditCategory] = useState('contract');
  const [editErrors, setEditErrors] = useState<Record<string, string>>({});
  const [editFormError, setEditFormError] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);

  const [cloneSource, setCloneSource] = useState<TemplateDto | null>(null);
  const [cloneName, setCloneName] = useState('');
  const [cloneSlug, setCloneSlug] = useState('');
  const [cloneCategory, setCloneCategory] = useState('contract');
  const [cloneErrors, setCloneErrors] = useState<Record<string, string>>({});
  const [cloneFormError, setCloneFormError] = useState<string | null>(null);
  const [cloning, setCloning] = useState(false);

  const [toast, setToast] = useState<{ type: 'success' | 'error' | 'info'; message: string } | null>(null);
  const viewMode: 'cards' | 'table' = searchParams.get('view') === 'cards' ? 'cards' : 'table';

  const handleViewModeChange = (mode: 'cards' | 'table') => {
    const params = new URLSearchParams(searchParams.toString());
    params.set('view', mode);
    router.replace(`${pathname}?${params.toString()}`, { scroll: false });
  };

  const executeStatusChange = async () => {
    if (!toggleStatusTarget) return;
    const { id, name, currentlyActive } = toggleStatusTarget;
    setTogglingStatus(true);
    clearConflict();
    try {
      const { data: latest, etag } = await templatesApi.getTemplateWithETag(id);
      if (currentlyActive) {
        await templatesApi.deactivateTemplate(id, etag);
      } else {
        await templatesApi.updateTemplate(
          id,
          {
            name: latest.name,
            category: latest.category ?? null,
            isActive: true,
          },
          etag,
        );
      }
      setToggleStatusTarget(null);
      await invalidate();
      await refresh();
      setToast({
        type: 'success',
        message: currentlyActive
          ? `ระงับการใช้งานแม่แบบ "${name}" เรียบร้อยแล้ว`
          : `เปิดใช้งานแม่แบบ "${name}" เรียบร้อยแล้ว`,
      });
    } catch (err: unknown) {
      setToggleStatusTarget(null);
      if (!captureConflict(err)) {
        setToast({
          type: 'error',
          message: extractErrorMessage(
            err,
            currentlyActive ? 'ระงับการใช้งานล้มเหลว' : 'เปิดใช้งานแม่แบบล้มเหลว',
          ),
        });
      }
    } finally {
      setTogglingStatus(false);
    }
  };

  const openEditModal = (item: TemplateDto) => {
    setEditTarget(item);
    setEditName(item.name);
    setEditCategory(item.category || 'contract');
    setEditErrors({});
    setEditFormError(null);
  };

  const executeEditMetadata = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editTarget) return;

    const parsed = UpdateTemplateRequestSchema.safeParse({
      name: editName.trim(),
      category: editCategory,
    });
    if (!parsed.success) {
      setEditErrors(toFieldErrorMap(parsed.error));
      setEditFormError('กรุณาตรวจสอบข้อมูลชื่อแม่แบบและหมวดหมู่ให้ถูกต้อง');
      return;
    }

    setEditErrors({});
    setEditFormError(null);
    setEditing(true);
    clearConflict();
    try {
      const { etag } = await templatesApi.getTemplateWithETag(editTarget.id);
      await templatesApi.updateTemplate(
        editTarget.id,
        {
          name: parsed.data.name.trim(),
          category: parsed.data.category ?? null,
        },
        etag,
      );
      const savedName = parsed.data.name.trim();
      setEditTarget(null);
      await invalidate();
      await refresh();
      setToast({ type: 'success', message: `บันทึกข้อมูลแม่แบบ "${savedName}" เรียบร้อยแล้ว` });
    } catch (err: unknown) {
      if (captureConflict(err)) {
        setEditTarget(null);
      } else {
        setEditFormError(extractErrorMessage(err, 'แก้ไขข้อมูลแม่แบบไม่สำเร็จ'));
      }
    } finally {
      setEditing(false);
    }
  };

  const openCloneModal = (item: TemplateDto) => {
    const baseSlug = `${item.slug}-copy`.slice(0, 64).replace(/-+$/, '') || `${item.slug.slice(0, 59)}-cp`;
    setCloneSource(item);
    setCloneName(`${item.name} (สำเนา)`);
    setCloneSlug(baseSlug);
    setCloneCategory(item.category || 'contract');
    setCloneErrors({});
    setCloneFormError(null);
  };

  const executeClone = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!cloneSource) return;

    const normalizedSlug = cloneSlug.trim().toLowerCase();
    const parsed = CreateTemplateRequestSchema.safeParse({
      name: cloneName.trim(),
      slug: normalizedSlug,
      category: cloneCategory,
    });
    if (!parsed.success) {
      setCloneErrors(toFieldErrorMap(parsed.error));
      setCloneFormError('กรุณาตรวจสอบชื่อแม่แบบและ Slug ให้ถูกต้อง');
      return;
    }

    setCloneErrors({});
    setCloneFormError(null);
    setCloning(true);

    try {
      const fmt = (cloneSource.fileFormat || 'html').toLowerCase();
      const fallbackExt = fmt === 'docx' || fmt === 'xlsx' ? fmt : 'html';
      const { blob, fileName } = await templatesApi.downloadTemplate(cloneSource.id);
      const sourceMappings = await templatesApi.getTemplateMappings(cloneSource.id).catch(() => []);
      const sourceDatasets = await getTemplateDatasets(cloneSource.id).catch(() => []);

      const formData = new FormData();
      formData.append('name', parsed.data.name.trim());
      formData.append('slug', parsed.data.slug);
      formData.append('category', parsed.data.category);
      formData.append('file', blob, fileName || `${parsed.data.slug}.${fallbackExt}`);

      const created = await templatesApi.createTemplate(formData);

      let partialWarning: string | null = null;
      try {
        if (sourceDatasets.length > 0 || sourceMappings.length > 0) {
          const initialMeta = await templatesApi.getTemplateWithETag(created.id);
          let currentEtag = initialMeta.etag;

          if (sourceDatasets.length > 0) {
            await saveTemplateDatasets(
              created.id,
              sourceDatasets.map((ds, idx) => ({
                datasetId: ds.datasetId,
                alias: ds.alias,
                sortOrder: ds.sortOrder ?? idx,
              })),
              currentEtag,
            );
            const refreshedMeta = await templatesApi.getTemplateWithETag(created.id);
            currentEtag = refreshedMeta.etag;
          }

          if (sourceMappings.length > 0) {
            const mappingItems = sourceMappings.map(dtoToRow).map((row, idx) => rowToSaveItem(row, idx));
            await templatesApi.saveTemplateMappings(created.id, mappingItems, currentEtag);
          }
        }
      } catch {
        partialWarning = 'สร้างสำเนาแม่แบบแล้ว แต่ไม่สามารถคัดลอกฟิลด์หรือชุดข้อมูลทั้งหมดได้';
      }

      setCloneSource(null);
      await invalidate();
      await refresh();
      setToast(
        partialWarning
          ? { type: 'info', message: partialWarning }
          : { type: 'success', message: `สร้างสำเนาแม่แบบ "${parsed.data.name.trim()}" สำเร็จ` },
      );
    } catch (err: unknown) {
      setCloneFormError(extractErrorMessage(err, 'ทำสำเนาแม่แบบไม่สำเร็จ'));
    } finally {
      setCloning(false);
    }
  };

  const handleDownload = async (id: string, slug: string, fileFormat?: string | null) => {
    const fmt = (fileFormat || 'html').toLowerCase();
    const fallbackExt = fmt === 'docx' || fmt === 'xlsx' ? fmt : 'html';
    try {
      const { blob, fileName } = await templatesApi.downloadTemplate(id);
      downloadBlobFile(blob, fileName || `${slug}.${fallbackExt}`);
    } catch (err: unknown) {
      setToast({ type: 'error', message: extractErrorMessage(err, 'ดาวน์โหลดแม่แบบล้มเหลว') });
    }
  };

  const buildDropdownItems = (item: TemplateDto) => {
    const fmt = (item.fileFormat || 'html').toLowerCase();
    const isCurrentlyActive = item.isActive !== false;
    return [
      ...(fmt === 'html'
        ? [
            {
              id: 'studio',
              label: 'แก้ไขโค้ด (Monaco Studio)',
              icon: FileCode,
              onClick: () => onOpenStudio(item.id),
            },
          ]
        : []),
      {
        id: 'mapping',
        label: 'กำหนดฟิลด์ (Field Mapping)',
        icon: GitFork,
        onClick: () => onOpenMapping(item.id),
      },
      {
        id: 'edit',
        label: 'แก้ไขข้อมูลแม่แบบ',
        icon: Edit3,
        onClick: () => openEditModal(item),
      },
      {
        id: 'clone',
        label: 'ทำสำเนาแม่แบบ',
        icon: Copy,
        onClick: () => openCloneModal(item),
      },
      ...(onOpenVersionHistory
        ? [
            {
              id: 'history',
              label: 'ประวัติเวอร์ชัน',
              icon: History,
              onClick: () => onOpenVersionHistory(item.id),
            },
          ]
        : []),
      {
        id: 'download',
        label: fmt === 'html' ? 'ดาวน์โหลดไฟล์ HTML' : 'ดาวน์โหลดไฟล์ต้นฉบับ',
        icon: Download,
        onClick: () => void handleDownload(item.id, item.slug, item.fileFormat),
      },
      {
        id: 'toggle-status',
        label: isCurrentlyActive ? 'ระงับการใช้งาน' : 'เปิดใช้งานอีกครั้ง',
        icon: isCurrentlyActive ? Trash2 : Power,
        danger: isCurrentlyActive,
        onClick: () =>
          setToggleStatusTarget({
            id: item.id,
            name: item.name,
            currentlyActive: isCurrentlyActive,
          }),
      },
    ];
  };

  const categoryOptions = [
    { value: 'all', label: 'ทุกหมวดหมู่' },
    { value: 'contract', label: 'สัญญา/นิติกรรม' },
    { value: 'financial', label: 'การเงิน/ใบเสร็จ' },
    { value: 'official', label: 'หนังสือสำคัญ' },
    { value: 'hr', label: 'บุคคล/ภายใน' },
    { value: 'operations', label: 'ปฏิบัติการทั่วไป' },
  ];

  const tableColumns: Column<TemplateDto>[] = [
    {
      header: 'ชื่อแม่แบบเอกสาร',
      accessor: (item) => {
        const cat = (item.category || 'operations') as DocumentCategory;
        const fmt = (item.fileFormat || 'html') as DocumentFormat;
        return (
          <div className="flex items-center gap-2">
            <Badge category={cat} dot size="sm">
              {tokens.categories[cat]?.label || item.category}
            </Badge>
            <span
              className="font-bold text-textPrimary hover:text-sky-600 cursor-pointer truncate max-w-xs transition-colors"
              onClick={() => (fmt === 'html' ? onOpenStudio(item.id) : onOpenMapping(item.id))}
              title={item.name}
            >
              {item.name}
            </span>
          </div>
        );
      },
    },
    {
      header: 'Slug',
      accessor: (item) => (
        <span className="font-mono text-xs text-sky-700 bg-sky-50 px-2 py-0.5 rounded-sm border border-sky-200">
          {item.slug}
        </span>
      ),
    },
    {
      header: 'รูปแบบ / Engine',
      accessor: (item) => {
        const fmt = (item.fileFormat || 'html') as DocumentFormat;
        return (
          <Badge format={fmt} size="sm">
            {tokens.formats[fmt]?.label || fmt.toUpperCase()}
          </Badge>
        );
      },
      align: 'center',
    },
    {
      header: 'สถานะ',
      accessor: (item) => (
        <div className="flex items-center justify-center gap-1.5 text-[11px] font-medium text-textSecondary">
          <span className={`w-2 h-2 rounded-full ${item.isActive !== false ? 'bg-emerald-500' : 'bg-slate-300'}`} />
          <span>{item.isActive !== false ? 'Active' : 'Inactive'}</span>
        </div>
      ),
      align: 'center',
    },
    {
      header: 'แก้ไขล่าสุด',
      accessor: (item) => (
        <span className="text-[11px] font-mono text-textMuted">
          {formatThaiDate(item.updatedAt ?? item.createdAt)}
        </span>
      ),
      align: 'center',
    },
    {
      header: 'การจัดการ',
      accessor: (item) => (
        <div className="flex items-center justify-end gap-1.5">
          <Button
            variant="primary"
            size="sm"
            icon={Play}
            onClick={() => onOpenGenerator(item.slug)}
          >
            สร้างเอกสาร
          </Button>
          <Dropdown
            align="right"
            items={buildDropdownItems(item)}
          />
        </div>
      ),
      align: 'right',
    },
  ];

  return (
    <div className="space-y-4">
      {/* Metric Tiles */}
      <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
        <StatBlock
          label="แม่แบบทั้งหมด"
          value={templates.length}
          category="official"
          icon={FileText}
        />
        <StatBlock
          label="สัญญา / นิติกรรม"
          value={templates.filter((t) => t.category === 'contract').length}
          category="contract"
        />
        <StatBlock
          label="การเงิน / ใบเสร็จ"
          value={templates.filter((t) => t.category === 'financial').length}
          category="financial"
        />
        <StatBlock
          label="ปฏิบัติการ / ทั่วไป"
          value={templates.filter((t) => t.category === 'operations' || t.category === 'hr').length}
          category="operations"
        />
      </div>

      {/* Toolbar */}
      <Toolbar
        leftSlot={
          <>
            <div className="w-56">
              <Input
                placeholder="ค้นหาแม่แบบ..."
                icon={Search}
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
              />
            </div>
            <div className="w-48">
              <Select
                options={categoryOptions}
                value={selectedCategory}
                onChange={(e) => setSelectedCategory(e.target.value as DocumentCategory | 'all')}
              />
            </div>
          </>
        }
        rightSlot={
          <div className="flex items-center gap-2">
            {/* View Switcher: Table vs Cards */}
            <div className="flex items-center border border-border rounded-sm overflow-hidden bg-surface">
              <button
                type="button"
                onClick={() => handleViewModeChange('table')}
                aria-label="มุมมองตาราง"
                aria-pressed={viewMode === 'table'}
                className={`p-1.5 transition-colors cursor-pointer ${
                  viewMode === 'table'
                    ? 'bg-primaryLight text-primary font-semibold'
                    : 'text-textMuted hover:text-textPrimary hover:bg-surfaceSubtle'
                }`}
                title="มุมมองตาราง (Table View)"
              >
                <List className="w-4 h-4" />
              </button>
              <button
                type="button"
                onClick={() => handleViewModeChange('cards')}
                aria-label="มุมมองการ์ด"
                aria-pressed={viewMode === 'cards'}
                className={`p-1.5 transition-colors cursor-pointer ${
                  viewMode === 'cards'
                    ? 'bg-primaryLight text-primary font-semibold'
                    : 'text-textMuted hover:text-textPrimary hover:bg-surfaceSubtle'
                }`}
                title="มุมมองการ์ด (Card Grid)"
              >
                <LayoutGrid className="w-4 h-4" />
              </button>
            </div>

            <Button
              variant="primary"
              icon={Plus}
              onClick={() => setIsChoiceModalOpen(true)}
            >
              สร้างแม่แบบใหม่
            </Button>
          </div>
        }
      />

      <ConflictBanner
        conflict={conflict}
        onReload={async () => {
          clearConflict();
          await refresh();
        }}
        onDismiss={clearConflict}
      />

      {/* Cards Grid */}
      {error ? (
        <div className="p-12 text-center flex flex-col items-center justify-center gap-3 bg-red-50/50 border border-red-100 rounded-sm">
          <AlertCircle className="w-8 h-8 text-red-500" />
          <div className="space-y-1">
            <h3 className="text-sm font-bold text-red-700">เกิดข้อผิดพลาดในการโหลดข้อมูล</h3>
            <p className="text-xs text-red-600/80">{error}</p>
          </div>
          <Button variant="outline" size="sm" icon={RefreshCw} onClick={refresh} className="mt-2 bg-white">
            ลองอีกครั้ง
          </Button>
        </div>
      ) : loading ? (
        <div className="p-12 text-center text-xs text-textMuted flex items-center justify-center gap-2">
          <span className="w-4 h-4 border-2 border-primary border-t-transparent rounded-full animate-spin" />
          <span>กำลังโหลด...</span>
        </div>
      ) : filteredTemplates.length === 0 ? (
        <EmptyState
          title="ไม่พบข้อมูล"
          description="ไม่มีแม่แบบในหมวดหมู่นี้"
          actionLabel="สร้างแม่แบบ"
          onAction={() => setIsChoiceModalOpen(true)}
        />
      ) : viewMode === 'table' ? (
        <Table<TemplateDto>
          columns={tableColumns}
          data={filteredTemplates}
          keyExtractor={(t) => t.id}
          emptyMessage="ไม่มีแม่แบบในหมวดหมู่นี้"
        />
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
          {filteredTemplates.map((t) => {
            const cat = (t.category || 'operations') as DocumentCategory;
            const fmt = (t.fileFormat || 'html') as DocumentFormat;

            return (
              <CardBlock key={t.id} category={cat} hoverable className="flex flex-col justify-between p-3.5 space-y-3">
                {/* Header */}
                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-1.5">
                    <Badge category={cat} dot size="sm">
                      {tokens.categories[cat]?.label || t.category}
                    </Badge>
                    <div className="flex items-center gap-1">
                      <Badge format={fmt} size="sm">
                        {tokens.formats[fmt]?.label || fmt.toUpperCase()}
                      </Badge>
                    </div>
                  </div>

                  <h3
                    className="text-xs font-bold text-textPrimary truncate cursor-pointer hover:text-sky-600 transition-colors"
                    title={t.name}
                    onClick={() => (fmt === 'html' ? onOpenStudio(t.id) : onOpenMapping(t.id))}
                  >
                    {t.name}
                  </h3>

                  <div className="flex items-center justify-between">
                    <p className="text-[11px] font-mono text-textMuted truncate">
                      slug: <span className="text-sky-700">{t.slug}</span>
                    </p>
                    <div className="flex items-center gap-1 text-[10px] text-textMuted font-medium">
                      <span className={`w-1.5 h-1.5 rounded-full ${t.isActive !== false ? 'bg-emerald-500' : 'bg-slate-300'}`} />
                      {t.isActive !== false ? 'Active' : 'Inactive'}
                    </div>
                  </div>
                  
                  <div className="text-[10px] text-textMuted font-mono">
                    {formatThaiDate(t.updatedAt ?? t.createdAt)}
                  </div>
                </div>

                {/* Footer Actions */}
                <div className="pt-2 border-t border-border flex items-center justify-between gap-1">
                  <Dropdown
                    align="left"
                    items={buildDropdownItems(t)}
                  />

                  <Button
                    variant="primary"
                    size="sm"
                    icon={Play}
                    onClick={() => onOpenGenerator(t.slug)}
                  >
                    สร้างเอกสาร
                  </Button>
                </div>
              </CardBlock>
            );
          })}
        </div>
      )}

      {/* Choice Modal */}
      <CreateTemplateChoiceModal
        isOpen={isChoiceModalOpen}
        onClose={() => setIsChoiceModalOpen(false)}
        onSelectOffice={() => {
          if (onNavigateUpload) onNavigateUpload();
        }}
        onOpenStudio={(templateId) => onOpenStudio(templateId)}
        onCreated={() => refresh()}
      />

      <ConfirmModal
        isOpen={toggleStatusTarget !== null}
        onClose={() => {
          if (!togglingStatus) setToggleStatusTarget(null);
        }}
        onConfirm={() => void executeStatusChange()}
        title={
          toggleStatusTarget?.currentlyActive
            ? 'ยืนยันการระงับการใช้งานแม่แบบ'
            : 'ยืนยันการเปิดใช้งานแม่แบบ'
        }
        message={
          toggleStatusTarget?.currentlyActive ? (
            <>
              คุณต้องการระงับการใช้งานแม่แบบ{' '}
              <strong className="text-textPrimary">&ldquo;{toggleStatusTarget?.name}&rdquo;</strong>{' '}
              ใช่หรือไม่? แม่แบบที่ถูกระงับจะไม่สามารถใช้สร้างเอกสารใหม่ได้ชั่วคราว
            </>
          ) : (
            <>
              คุณต้องการเปิดใช้งานแม่แบบ{' '}
              <strong className="text-textPrimary">&ldquo;{toggleStatusTarget?.name}&rdquo;</strong>{' '}
              อีกครั้งใช่หรือไม่?
            </>
          )
        }
        confirmLabel={toggleStatusTarget?.currentlyActive ? 'ระงับการใช้งาน' : 'เปิดใช้งาน'}
        variant={toggleStatusTarget?.currentlyActive ? 'danger' : 'primary'}
        loading={togglingStatus}
      />

      {/* Edit Metadata Modal */}
      <Modal
        isOpen={editTarget !== null}
        onClose={() => {
          if (!editing) setEditTarget(null);
        }}
        title="แก้ไขข้อมูลแม่แบบเอกสาร"
        maxWidth="md"
        footer={
          <>
            <Button
              type="button"
              variant="outline"
              onClick={() => setEditTarget(null)}
              disabled={editing}
            >
              ยกเลิก
            </Button>
            <Button type="submit" form="edit-template-metadata-form" variant="primary" loading={editing}>
              บันทึกการเปลี่ยนแปลง
            </Button>
          </>
        }
      >
        <form id="edit-template-metadata-form" onSubmit={(e) => void executeEditMetadata(e)} className="space-y-3">
          {editFormError && (
            <div className="p-2.5 rounded-sm bg-red-50 border border-red-200 text-red-700 text-xs flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{editFormError}</span>
            </div>
          )}

          <Input
            label="ชื่อแม่แบบเอกสาร"
            value={editName}
            onChange={(e) => {
              setEditName(e.target.value);
              setEditErrors((prev) => ({ ...prev, name: '' }));
            }}
            error={editErrors.name}
            placeholder="เช่น สัญญาซื้อขายมาตรฐาน"
            autoFocus
          />

          <Input
            label="รหัสอ้างอิง (Slug)"
            value={editTarget?.slug ?? ''}
            disabled
            helperText="รหัส Slug ไม่สามารถเปลี่ยนแปลงได้หลังสร้างแม่แบบ"
          />

          <Select
            label="หมวดหมู่เอกสาร"
            value={editCategory}
            onChange={(e) => setEditCategory(e.target.value)}
            options={categoryOptions.filter((opt) => opt.value !== 'all')}
            error={editErrors.category}
          />
        </form>
      </Modal>

      {/* Clone Template Modal */}
      <Modal
        isOpen={cloneSource !== null}
        onClose={() => {
          if (!cloning) setCloneSource(null);
        }}
        title={`ทำสำเนาแม่แบบ: ${cloneSource?.name ?? ''}`}
        maxWidth="md"
        footer={
          <>
            <Button
              type="button"
              variant="outline"
              onClick={() => setCloneSource(null)}
              disabled={cloning}
            >
              ยกเลิก
            </Button>
            <Button type="submit" form="clone-template-form" variant="primary" loading={cloning}>
              สร้างสำเนาแม่แบบ
            </Button>
          </>
        }
      >
        <form id="clone-template-form" onSubmit={(e) => void executeClone(e)} className="space-y-3">
          <p className="text-[11px] text-textMuted">
            ระบบจะคัดลอกไฟล์แม่แบบต้นฉบับ การเชื่อมโยงฟิลด์ (Field Mappings) และชุดข้อมูล SQL ทั้งหมดไปยังแม่แบบใหม่
          </p>

          {cloneFormError && (
            <div className="p-2.5 rounded-sm bg-red-50 border border-red-200 text-red-700 text-xs flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{cloneFormError}</span>
            </div>
          )}

          <Input
            label="ชื่อแม่แบบใหม่"
            value={cloneName}
            onChange={(e) => {
              setCloneName(e.target.value);
              setCloneErrors((prev) => ({ ...prev, name: '' }));
            }}
            error={cloneErrors.name}
            autoFocus
          />

          <Input
            label="รหัสอ้างอิง (Slug)"
            value={cloneSlug}
            onChange={(e) => {
              setCloneSlug(e.target.value.toLowerCase().replace(/[^a-z0-9-]/g, '-'));
              setCloneErrors((prev) => ({ ...prev, slug: '' }));
            }}
            error={cloneErrors.slug}
            helperText="ใช้ตัวอักษรพิมพ์เล็ก ตัวเลข และขีดกลาง (-) เท่านั้น"
          />

          <Select
            label="หมวดหมู่เอกสาร"
            value={cloneCategory}
            onChange={(e) => setCloneCategory(e.target.value)}
            options={categoryOptions.filter((opt) => opt.value !== 'all')}
            error={cloneErrors.category}
          />
        </form>
      </Modal>

      {toast && (
        <Toast
          type={toast.type}
          message={toast.message}
          onClose={() => setToast(null)}
        />
      )}
    </div>
  );
};
