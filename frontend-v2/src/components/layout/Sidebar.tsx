'use client';

import { Layers, LogOut, MoreVertical, Settings } from 'lucide-react';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import type { NavigationItemId } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import { canAccessNav } from '@/lib/rbac';
import { navSections } from './navConfig';

export interface SidebarProps {
  isOpen: boolean;
  activeItem: NavigationItemId;
  onSelectItem: (id: NavigationItemId) => void;
}

export const Sidebar: React.FC<SidebarProps> = ({ isOpen, activeItem, onSelectItem }) => {
  const { user, tenantRole, tenantId, systemRole, logout } = useAuthContext();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const handleClickOutside = (e: MouseEvent) => {
      if (menuRef.current && !menuRef.current.contains(e.target as Node)) {
        setMenuOpen(false);
      }
    };
    if (menuOpen) document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, [menuOpen]);

  const displayName = user?.displayName?.trim() || user?.email || 'Portal User';
  const initials =
    displayName
      .split(/\s+/)
      .slice(0, 2)
      .map((part) => part[0] ?? '')
      .join('')
      .toUpperCase() || 'SM';

  return (
    <aside
      className={`bg-surface border-r border-border flex flex-col justify-between transition-all duration-200 select-none z-10 ${
        isOpen ? 'w-56' : 'w-14'
      }`}
    >
      <div className="h-12 border-b border-border flex items-center px-3.5 gap-2.5 bg-surface">
        <div className="w-7 h-7 rounded-sm bg-primary text-white flex items-center justify-center shrink-0 shadow-xs">
          <Layers className="w-4 h-4" />
        </div>
        {isOpen && (
          <div className="flex flex-col overflow-hidden">
            <span className="text-xs font-bold tracking-tight text-textPrimary leading-tight">
              SMK DOC V2
            </span>
            <span className="text-[10px] text-textMuted tracking-tight leading-tight truncate">
              Document Microservice
            </span>
          </div>
        )}
      </div>

      <div className="flex-1 overflow-y-auto py-2.5 px-2 space-y-4">
        {navSections.map((section) => {
          if (section.plane === 'workspace' && !tenantId) {
            return null;
          }
          const visibleItems = section.items.filter((item) =>
            canAccessNav(tenantRole, item.id, systemRole),
          );
          if (visibleItems.length === 0) return null;

          return (
            <div key={section.title} className="space-y-1">
              {isOpen && (
                <p className="px-2 text-[10px] font-semibold uppercase tracking-wider text-textMuted">
                  {section.title}
                </p>
              )}
              <div className="space-y-0.5">
                {visibleItems.map((item) => {
                  const Icon = item.icon;
                  const isActive = activeItem === item.id;
                  return (
                    <button
                      key={item.id}
                      type="button"
                      onClick={() => onSelectItem(item.id)}
                      title={!isOpen ? item.label : undefined}
                      className={`w-full flex items-center gap-2.5 px-2.5 py-1.5 rounded-sm text-xs font-medium transition-colors cursor-pointer ${
                        isActive
                          ? 'bg-primaryLight text-primaryDark font-semibold border-l-2 border-primary'
                          : 'text-textSecondary hover:text-textPrimary hover:bg-surfaceSubtle'
                      } ${!isOpen ? 'justify-center px-0' : ''}`}
                    >
                      <Icon
                        className={`w-4 h-4 shrink-0 ${isActive ? 'text-primary' : 'text-textMuted'}`}
                      />
                      {isOpen && (
                        <div className="flex-1 flex items-center justify-between text-left min-w-0">
                          <span className="truncate">{item.label}</span>
                          {item.tag && (
                            <span className="px-1 py-0.2 rounded-xs text-[9px] font-semibold bg-primaryLight text-primaryDark">
                              {item.tag}
                            </span>
                          )}
                        </div>
                      )}
                    </button>
                  );
                })}
              </div>
            </div>
          );
        })}
      </div>

      <div className="p-2 border-t border-border bg-surfaceSubtle/60 relative" ref={menuRef}>
        <div
          className={`flex items-center gap-2.5 p-1.5 rounded-sm ${!isOpen ? 'justify-center' : ''}`}
        >
          <div className="relative w-6 h-6 rounded-sm bg-primary text-white font-semibold text-[10px] flex items-center justify-center shrink-0">
            {initials}
            <span className="absolute -bottom-0.5 -right-0.5 w-2 h-2 bg-emerald-500 border border-surface rounded-[2px]" />
          </div>

          {isOpen && (
            <>
              <div className="flex-1 flex flex-col text-left overflow-hidden min-w-0">
                <span className="text-[11px] font-semibold text-textPrimary leading-tight truncate">
                  {displayName}
                </span>
                <span className="text-[9px] text-textMuted leading-tight truncate">
                  {user?.email ?? ''}
                </span>
              </div>
              <button
                type="button"
                onClick={() => setMenuOpen((v) => !v)}
                className="p-1 rounded-sm text-textMuted hover:text-textPrimary hover:bg-surface transition-colors cursor-pointer shrink-0"
                title="เมนูบัญชี"
                aria-label="เมนูบัญชี"
              >
                <MoreVertical className="w-3.5 h-3.5" />
              </button>
            </>
          )}
        </div>

        {menuOpen && isOpen && (
          <div className="absolute bottom-full left-2 right-2 mb-1 bg-surface border border-border rounded-sm shadow-md z-50">
            <div className="px-3 py-2 border-b border-border">
              <div className="flex items-center justify-between gap-2">
                <p className="text-[11px] font-semibold text-textPrimary truncate">{displayName}</p>
                <span className="shrink-0 px-1.5 py-0.5 rounded-xs text-[9px] font-semibold bg-primaryLight text-primaryDark">
                  {systemRole === 'SuperAdmin' ? 'SuperAdmin' : (tenantRole ?? 'User')}
                </span>
              </div>
              <p className="text-[10px] text-textMuted truncate mt-0.5">{user?.email}</p>
            </div>
            <div className="py-1">
              {tenantId && canAccessNav(tenantRole, 'settings', systemRole) && (
                <button
                  type="button"
                  onClick={() => {
                    setMenuOpen(false);
                    onSelectItem('settings');
                  }}
                  className="w-full text-left px-3 py-1.5 text-xs font-medium flex items-center gap-2 text-textPrimary hover:bg-surfaceSubtle cursor-pointer"
                >
                  <Settings className="w-3.5 h-3.5 shrink-0" />
                  สถานะและตั้งค่า
                </button>
              )}
              <button
                type="button"
                onClick={() => {
                  setMenuOpen(false);
                  void logout();
                }}
                className="w-full text-left px-3 py-1.5 text-xs font-medium flex items-center gap-2 text-red-600 hover:bg-surfaceSubtle hover:text-red-700 cursor-pointer"
              >
                <LogOut className="w-3.5 h-3.5 shrink-0" />
                ออกจากระบบ
              </button>
            </div>
          </div>
        )}
      </div>
    </aside>
  );
};
