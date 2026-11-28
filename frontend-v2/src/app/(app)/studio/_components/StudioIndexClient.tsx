'use client';

import React, { useState } from 'react';
import { useRouter } from 'next/navigation';
import { Code2, Plus, ArrowRight, FileCode, RefreshCw, AlertCircle } from 'lucide-react';
import { RequireRole } from '@/components/ui/RequireRole';
import { Badge, Button, CardBlock, EmptyState, PageHeader } from '@/components/ui';
import { CreateTemplateChoiceModal, useTemplates } from '@/features/templates';
import { tokens, type DocumentCategory } from '@/tokens';
import { formatThaiDate } from '@/utils/format';

export function StudioIndexClient() {
  const router = useRouter();
  const { templates, loading, error, refresh } = useTemplates();
  const [isChoiceOpen, setIsChoiceOpen] = useState(false);

  const htmlTemplates = templates.filter((t) => (t.fileFormat || 'html') === 'html');

  return (
    <RequireRole role="Developer">
      <div className="space-y-4">
        <PageHeader
          title="HTML Template Studio (เลือกแม่แบบที่ต้องการแก้ไข)"
          description="เลือกแม่แบบ HTML เพื่อเปิดแก้ไขโค้ด Handlebars, Header/Footer และ Live PDF Preview ใน Monaco Studio"
          icon={Code2}
          iconColor="sky"
          rightSlot={
            <div className="flex items-center gap-2">
              <Button variant="outline" size="sm" icon={RefreshCw} loading={loading} onClick={() => void refresh()}>
                รีเฟรช
              </Button>
              <Button variant="primary" size="sm" icon={Plus} onClick={() => setIsChoiceOpen(true)}>
                สร้างแม่แบบ HTML ใหม่
              </Button>
            </div>
          }
        />

        {error && (
          <div className="p-3 bg-red-50 border border-red-200 rounded-sm text-xs text-red-700 flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{error}</span>
          </div>
        )}

        {loading ? (
          <div className="p-12 text-center text-xs text-textMuted flex items-center justify-center gap-2">
            <span className="w-4 h-4 border-2 border-primary border-t-transparent rounded-full animate-spin" />
            <span>กำลังโหลดรายการแม่แบบ HTML...</span>
          </div>
        ) : htmlTemplates.length === 0 ? (
          <EmptyState
            icon={FileCode}
            title="ยังไม่มีแม่แบบ HTML ในโปรเจกต์นี้"
            description="สร้างแม่แบบ HTML ใหม่เพื่อเริ่มออกแบบด้วย Monaco Editor และ Live Preview หรืออัปโหลดไฟล์ Word/Excel ที่เมนู Upload"
            actionLabel="สร้างแม่แบบ HTML ใหม่"
            onAction={() => setIsChoiceOpen(true)}
          />
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
            {htmlTemplates.map((tpl) => {
              const cat = (tpl.category || 'operations') as DocumentCategory;
              return (
                <CardBlock key={tpl.id} category={cat} hoverable className="p-4 flex flex-col justify-between space-y-3">
                  <div className="space-y-2">
                    <div className="flex items-center justify-between gap-2">
                      <Badge category={cat} dot size="sm">
                        {tokens.categories[cat]?.label || tpl.category || 'ทั่วไป'}
                      </Badge>
                      <span
                        className={`text-[10px] font-medium px-1.5 py-0.5 rounded-xs border ${
                          tpl.isActive !== false
                            ? 'bg-emerald-50 text-emerald-700 border-emerald-200'
                            : 'bg-slate-100 text-slate-600 border-slate-200'
                        }`}
                      >
                        {tpl.isActive !== false ? 'Active' : 'Inactive'}
                      </span>
                    </div>
                    <div>
                      <h3 className="text-xs font-bold text-textPrimary truncate" title={tpl.name}>
                        {tpl.name}
                      </h3>
                      <p className="text-[11px] font-mono text-sky-700 truncate mt-0.5">{tpl.slug}</p>
                    </div>
                    <p className="text-[10px] font-mono text-textMuted">
                      แก้ไขล่าสุด: {formatThaiDate(tpl.updatedAt ?? tpl.createdAt)}
                    </p>
                  </div>

                  <div className="pt-2 border-t border-border flex items-center justify-between gap-2">
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => router.push(`/mapping?templateId=${tpl.id}`)}
                    >
                      กำหนดฟิลด์
                    </Button>
                    <Button
                      variant="primary"
                      size="sm"
                      icon={ArrowRight}
                      onClick={() => router.push(`/studio/${tpl.id}`)}
                    >
                      เปิด Studio
                    </Button>
                  </div>
                </CardBlock>
              );
            })}
          </div>
        )}

        <CreateTemplateChoiceModal
          isOpen={isChoiceOpen}
          onClose={() => setIsChoiceOpen(false)}
          onSelectOffice={() => router.push('/upload')}
          onOpenStudio={(templateId) => router.push(`/studio/${templateId}`)}
          onCreated={() => void refresh()}
        />
      </div>
    </RequireRole>
  );
}
