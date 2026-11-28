'use client';

import React from 'react';
import { RequireRole } from '@/components/ui/RequireRole';
import { VersionHistoryView } from '@/features/version-history';

export interface VersionHistoryPageClientProps {
  initialTemplateId?: string;
}

export function VersionHistoryPageClient({ initialTemplateId }: VersionHistoryPageClientProps) {
  return (
    <RequireRole role="Developer">
      <VersionHistoryView initialTemplateId={initialTemplateId} />
    </RequireRole>
  );
}
