'use client';

import React, { useState } from 'react';
import { Database, ShieldAlert } from 'lucide-react';
import { Tabs } from '@/components/ui';
import { useAuthContext } from '@/contexts/AuthContext';
import { hasRole } from '@/lib/rbac';
import { useDataConnections } from '../hooks/useDataConnections';
import { ConnectionsSection } from './ConnectionsSection';
import { DatasetsSection } from './DatasetsSection';

export const DatasourcesView: React.FC = () => {
  const { role } = useAuthContext();
  const canManageConnections = hasRole(role, 'Admin');
  const [selectedTab, setSelectedTab] = useState<'connections' | 'datasets'>('connections');
  const activeTab: 'connections' | 'datasets' = canManageConnections ? selectedTab : 'datasets';
  const { connections } = useDataConnections();

  const tabs = canManageConnections
    ? [
        { id: 'connections', label: 'DataConnections', count: connections.length },
        { id: 'datasets', label: 'Datasets' },
      ]
    : [{ id: 'datasets', label: 'Datasets' }];

  return (
    <div className="h-full flex flex-col p-6 max-w-6xl mx-auto space-y-4">
      <div className="flex items-center gap-3 pb-3 border-b border-border">
        <div className="w-8 h-8 rounded-sm bg-slate-100 text-slate-600 flex items-center justify-center border border-slate-200 shrink-0">
          <Database className="w-4 h-4" />
        </div>
        <div>
          <p className="text-sm font-medium text-textPrimary">Data Sources</p>
          <p className="text-[11px] text-textMuted">DataConnection → Dataset → FieldMapping (SQL)</p>
        </div>
      </div>

      {!canManageConnections && (
        <div className="px-3 py-2 bg-sky-50 border border-sky-200 rounded-sm text-sky-900 text-xs flex items-center gap-2">
          <ShieldAlert className="w-4 h-4 shrink-0 text-sky-600" />
          <span>
            บทบาท Developer สามารถสร้าง/แก้ไขและทดสอบ SQL Datasets ได้ ส่วนการเพิ่มหรือแก้ไขข้อมูลเชื่อมต่อฐานข้อมูล (DataConnections) จำกัดเฉพาะผู้ดูแลระบบ (Admin)
          </span>
        </div>
      )}

      <Tabs
        tabs={tabs}
        activeTab={activeTab}
        onChange={(id) => setSelectedTab(id as 'connections' | 'datasets')}
        className="-mx-6 px-6"
      />

      <div className="space-y-4">
        {activeTab === 'connections' && canManageConnections && <ConnectionsSection />}
        {activeTab === 'datasets' && <DatasetsSection connections={connections} />}
      </div>
    </div>
  );
};
