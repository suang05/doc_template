'use client';

import { ArrowRight, Search } from 'lucide-react';
import type React from 'react';
import { useState } from 'react';
import type { NavigationItemId } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import { canAccessNav } from '@/lib/rbac';
import { Modal } from '../ui/Modal';
import { navSections } from './navConfig';

const commandSearchItems: {
  id: NavigationItemId;
  title: string;
  category: string;
  plane: 'management' | 'workspace';
}[] = navSections.flatMap((section) =>
  section.items.map((item) => ({
    id: item.id,
    title: item.label,
    category: section.title,
    plane: section.plane,
  })),
);

export interface CommandPaletteProps {
  isOpen: boolean;
  onClose: () => void;
  onNavigate: (id: NavigationItemId) => void;
}

export const CommandPalette: React.FC<CommandPaletteProps> = ({ isOpen, onClose, onNavigate }) => {
  const { tenantRole, tenantId, systemRole } = useAuthContext();
  const [searchQuery, setSearchQuery] = useState('');

  const filteredItems = commandSearchItems.filter((item) => {
    if (item.plane === 'workspace' && !tenantId) return false;
    if (!canAccessNav(tenantRole, item.id, systemRole)) return false;
    const q = searchQuery.toLowerCase();
    return item.title.toLowerCase().includes(q) || item.category.toLowerCase().includes(q);
  });

  const handleClose = () => {
    onClose();
    setSearchQuery('');
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={handleClose}
      title="ค้นหาด่วน & นำทาง (Quick Command Palette)"
      maxWidth="md"
    >
      <div className="space-y-3">
        <div className="flex items-center gap-2 px-2.5 py-1.5 bg-surfaceSubtle border border-border rounded-sm">
          <Search className="w-4 h-4 text-textMuted" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="พิมพ์คำค้นหาเมนู หรือการทำงาน..."
            className="flex-1 bg-transparent text-xs text-textPrimary outline-none placeholder:text-textMuted"
          />
        </div>

        <div className="space-y-1 max-h-64 overflow-y-auto">
          {filteredItems.length === 0 ? (
            <p className="text-xs text-textMuted text-center py-4">ไม่พบรายการที่ค้นหา</p>
          ) : (
            filteredItems.map((item) => (
              <button
                key={item.id}
                type="button"
                onClick={() => {
                  onNavigate(item.id);
                  handleClose();
                }}
                className="w-full flex items-center justify-between p-2 rounded-sm text-xs hover:bg-slate-100 transition-colors text-left cursor-pointer group"
              >
                <div className="flex items-center gap-2">
                  <span className="px-1.5 py-0.2 rounded-xs text-[10px] font-medium bg-surface border border-border text-textMuted">
                    {item.category}
                  </span>
                  <span className="font-semibold text-textPrimary group-hover:text-primary transition-colors">
                    {item.title}
                  </span>
                </div>
                <ArrowRight className="w-3.5 h-3.5 text-textMuted group-hover:text-primary transition-colors" />
              </button>
            ))
          )}
        </div>
      </div>
    </Modal>
  );
};
