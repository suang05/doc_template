import {
  Building2,
  Code2,
  Database,
  FileText,
  History,
  Key,
  LayoutTemplate,
  ListChecks,
  ListOrdered,
  Settings,
  ShieldCheck,
  Type,
  Upload,
  Users,
} from 'lucide-react';
import type React from 'react';
import type { NavigationItemId } from '@/constants/domain';

export const navRoutes: Record<NavigationItemId, string> = {
  'management-tenants': '/management/tenants',
  'management-users': '/management/users',
  'management-audit-logs': '/management/audit-logs',
  templates: '/templates',
  upload: '/templates/upload',
  studio: '/studio',
  generator: '/generator',
  'document-jobs': '/document-jobs',
  datasources: '/datasources',
  fonts: '/fonts',
  'api-keys': '/api-keys',
  users: '/users',
  logs: '/logs',
  'audit-logs': '/audit-logs',
  settings: '/settings',
};

export const navLabels: Record<NavigationItemId, string> = {
  'management-tenants': 'จัดการองค์กร (Tenants)',
  'management-users': 'ผู้ใช้แพลตฟอร์ม',
  'management-audit-logs': 'Global Audit Logs',
  templates: 'แม่แบบทั้งหมด',
  upload: 'อัปโหลดแม่แบบ (Staged)',
  studio: 'Template Studio',
  generator: 'สร้างเอกสาร',
  'document-jobs': 'งานแบบกลุ่ม (Batch Jobs)',
  datasources: 'Datasources & Datasets',
  fonts: 'ฟอนต์องค์กร (Fonts)',
  'api-keys': 'API Keys',
  users: 'สมาชิกองค์กร',
  logs: 'ประวัติการสร้างเอกสาร',
  'audit-logs': 'Tenant Audit Logs',
  settings: 'สถานะและตั้งค่า',
};

export interface NavSection {
  title: string;
  plane: 'management' | 'workspace';
  items: {
    id: NavigationItemId;
    label: string;
    icon: React.ComponentType<{ className?: string }>;
    tag?: string;
  }[];
}

export const navSections: NavSection[] = [
  {
    title: 'Control Plane (SuperAdmin)',
    plane: 'management',
    items: [
      {
        id: 'management-tenants',
        label: navLabels['management-tenants'],
        icon: Building2,
        tag: 'SA',
      },
      { id: 'management-users', label: navLabels['management-users'], icon: ShieldCheck },
      { id: 'management-audit-logs', label: navLabels['management-audit-logs'], icon: History },
    ],
  },
  {
    title: 'ออกแบบและจัดการแม่แบบ',
    plane: 'workspace',
    items: [
      { id: 'templates', label: navLabels.templates, icon: LayoutTemplate },
      { id: 'upload', label: navLabels.upload, icon: Upload },
      { id: 'studio', label: navLabels.studio, icon: Code2, tag: 'v2' },
      { id: 'datasources', label: navLabels.datasources, icon: Database },
      { id: 'fonts', label: navLabels.fonts, icon: Type },
    ],
  },
  {
    title: 'ปฏิบัติการและซัพพอร์ต',
    plane: 'workspace',
    items: [
      { id: 'generator', label: navLabels.generator, icon: FileText },
      { id: 'document-jobs', label: navLabels['document-jobs'], icon: ListChecks },
      { id: 'logs', label: navLabels.logs, icon: ListOrdered },
      { id: 'audit-logs', label: navLabels['audit-logs'], icon: History },
    ],
  },
  {
    title: 'ผู้ดูแลองค์กร',
    plane: 'workspace',
    items: [
      { id: 'api-keys', label: navLabels['api-keys'], icon: Key },
      { id: 'users', label: navLabels.users, icon: Users },
      { id: 'settings', label: navLabels.settings, icon: Settings },
    ],
  },
];

export function resolveActiveNavItem(pathname: string): NavigationItemId {
  if (pathname.startsWith('/management/users')) return 'management-users';
  if (pathname.startsWith('/management/audit-logs')) return 'management-audit-logs';
  if (pathname.startsWith('/management')) return 'management-tenants';
  if (pathname.startsWith('/templates/upload')) return 'upload';
  if (pathname.startsWith('/templates/') || pathname.startsWith('/studio')) return 'studio';
  if (pathname.startsWith('/templates')) return 'templates';
  if (pathname.startsWith('/document-jobs')) return 'document-jobs';
  if (pathname.startsWith('/datasources')) return 'datasources';
  if (pathname.startsWith('/fonts')) return 'fonts';
  if (pathname.startsWith('/api-keys')) return 'api-keys';
  if (pathname.startsWith('/users')) return 'users';
  if (pathname.startsWith('/logs')) return 'logs';
  if (pathname.startsWith('/audit-logs')) return 'audit-logs';
  if (pathname.startsWith('/settings')) return 'settings';
  return 'generator';
}
