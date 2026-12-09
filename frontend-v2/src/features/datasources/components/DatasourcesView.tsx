'use client';

import { Database } from 'lucide-react';
import { useState } from 'react';
import { PageHeader } from '@/components/ui/PageHeader';
import { Tabs } from '@/components/ui/Tabs';
import { ConnectionsSection } from './ConnectionsSection';
import { DatasetsSection } from './DatasetsSection';

export function DatasourcesView() {
  const [activeTab, setActiveTab] = useState<'connections' | 'datasets'>('connections');

  return (
    <div className="space-y-4">
      <PageHeader
        title="Datasources & Datasets"
        description="จัดการฐานข้อมูล Read-Only (SSRF-guarded) และชุดคำสั่ง SQL Parameterized Datasets สำหรับแม่แบบเอกสาร"
        icon={Database}
      />

      <Tabs
        tabs={[
          { id: 'connections', label: 'Data Connections' },
          { id: 'datasets', label: 'SQL Datasets' },
        ]}
        activeTab={activeTab}
        onChange={(id) => setActiveTab(id as 'connections' | 'datasets')}
      />

      {activeTab === 'connections' ? <ConnectionsSection /> : <DatasetsSection />}
    </div>
  );
}
