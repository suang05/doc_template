'use client';

import {
  ChevronLeft,
  ChevronRight,
  Home,
  PanelLeftClose,
  PanelLeftOpen,
  Search,
} from 'lucide-react';
import type React from 'react';
import { useEffect } from 'react';
import { TenantSwitcher } from './TenantSwitcher';

export interface TopbarProps {
  isSidebarOpen: boolean;
  onToggleSidebar: () => void;
  onNavigateHome?: () => void;
  onOpenSearch?: () => void;
  activeViewTitle?: string;
}

export const Topbar: React.FC<TopbarProps> = ({
  isSidebarOpen,
  onToggleSidebar,
  onNavigateHome,
  onOpenSearch,
  activeViewTitle,
}) => {
  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        onOpenSearch?.();
      }
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [onOpenSearch]);

  return (
    <header className="h-12 bg-surface border-b border-border px-3 flex items-center justify-between shrink-0 select-none z-20">
      <div className="flex items-center gap-1.5">
        <button
          type="button"
          onClick={onToggleSidebar}
          className="p-1.5 rounded-sm text-textSecondary hover:text-textPrimary hover:bg-surfaceSubtle transition-colors cursor-pointer"
          title={isSidebarOpen ? 'ย่อแถบข้าง' : 'ขยายแถบข้าง'}
          aria-label={isSidebarOpen ? 'ย่อแถบข้าง' : 'ขยายแถบข้าง'}
        >
          {isSidebarOpen ? (
            <PanelLeftClose className="w-4 h-4" />
          ) : (
            <PanelLeftOpen className="w-4 h-4" />
          )}
        </button>

        <div className="h-4 w-[1px] bg-border mx-1" />

        <button
          type="button"
          onClick={() => window.history.back()}
          className="p-1.5 rounded-sm text-textMuted hover:text-textPrimary hover:bg-surfaceSubtle transition-colors cursor-pointer"
          title="ย้อนกลับ"
          aria-label="ย้อนกลับ"
        >
          <ChevronLeft className="w-4 h-4" />
        </button>

        <button
          type="button"
          onClick={() => window.history.forward()}
          className="p-1.5 rounded-sm text-textMuted hover:text-textPrimary hover:bg-surfaceSubtle transition-colors cursor-pointer"
          title="ไปข้างหน้า"
          aria-label="ไปข้างหน้า"
        >
          <ChevronRight className="w-4 h-4" />
        </button>

        {onNavigateHome && (
          <div className="flex items-center ml-1">
            <button
              type="button"
              onClick={onNavigateHome}
              className="p-1.5 rounded-sm text-textSecondary hover:text-primary hover:bg-surfaceSubtle transition-colors cursor-pointer flex items-center"
              title="หน้าแรก"
              aria-label="หน้าแรก"
            >
              <Home className="w-4 h-4" />
            </button>
            {activeViewTitle && (
              <>
                <span className="text-textMuted text-xs select-none mx-1">/</span>
                <span className="text-xs font-medium text-textSecondary px-2 py-1 rounded-sm">
                  {activeViewTitle}
                </span>
              </>
            )}
          </div>
        )}
      </div>

      <div className="flex items-center gap-2">
        <TenantSwitcher />
        <button
          type="button"
          onClick={onOpenSearch}
          className="hidden md:flex items-center gap-1.5 bg-surfaceSubtle border border-border rounded-sm px-2 py-1 text-xs text-textMuted hover:border-slate-300 hover:text-textPrimary transition-colors cursor-pointer"
        >
          <Search className="w-3.5 h-3.5" />
          <span className="text-[11px]">ค้นหา...</span>
          <kbd className="px-1 py-0.2 bg-surface rounded-xs border border-border text-[9px] font-mono">
            ⌘K
          </kbd>
        </button>
      </div>
    </header>
  );
};
