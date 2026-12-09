'use client';

import { usePathname, useRouter } from 'next/navigation';
import type React from 'react';
import { useState } from 'react';
import type { NavigationItemId } from '@/constants/domain';
import { useAuthContext } from '@/contexts/AuthContext';
import { resolveHomeRoute } from '@/lib/auth/homeRoute';
import { CommandPalette } from './CommandPalette';
import { navLabels, navRoutes, resolveActiveNavItem } from './navConfig';
import { Sidebar } from './Sidebar';
import { SupportModeBanner } from './SupportModeBanner';
import { Topbar } from './Topbar';

export interface AppShellProps {
  children: React.ReactNode;
  showSupportBanner?: boolean;
}

export const AppShell: React.FC<AppShellProps> = ({ children, showSupportBanner = true }) => {
  const pathname = usePathname();
  const router = useRouter();
  const { systemRole, tenantRole, tenantId } = useAuthContext();
  const activeTab = resolveActiveNavItem(pathname);
  const navigate = (id: NavigationItemId) => router.push(navRoutes[id]);
  const homeRoute = resolveHomeRoute({ systemRole, tenantRole, tenantId });

  const [isSidebarOpen, setIsSidebarOpen] = useState(true);
  const [isSearchOpen, setIsSearchOpen] = useState(false);

  const isFixedViewport =
    (pathname.startsWith('/templates/') && !pathname.startsWith('/templates/upload')) ||
    pathname.startsWith('/studio') ||
    pathname.startsWith('/generator');

  return (
    <div className="flex h-screen w-screen overflow-hidden bg-canvas font-sans antialiased text-textPrimary">
      <Sidebar isOpen={isSidebarOpen} activeItem={activeTab} onSelectItem={navigate} />

      <div className="flex-1 flex flex-col h-full overflow-hidden">
        <Topbar
          isSidebarOpen={isSidebarOpen}
          onToggleSidebar={() => setIsSidebarOpen((v) => !v)}
          onNavigateHome={() => router.push(homeRoute)}
          onOpenSearch={() => setIsSearchOpen(true)}
          activeViewTitle={navLabels[activeTab]}
        />
        {showSupportBanner && <SupportModeBanner />}

        {isFixedViewport ? (
          <main className="flex-1 overflow-hidden p-2 md:p-3 bg-canvas flex flex-col min-h-0">
            {children}
          </main>
        ) : (
          <main className="flex-1 overflow-y-auto p-4 md:p-6 bg-canvas">
            <div className="max-w-7xl mx-auto w-full">{children}</div>
          </main>
        )}
      </div>

      <CommandPalette
        isOpen={isSearchOpen}
        onClose={() => setIsSearchOpen(false)}
        onNavigate={navigate}
      />
    </div>
  );
};
