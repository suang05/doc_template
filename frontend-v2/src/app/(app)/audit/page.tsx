import React, { Suspense } from 'react';
import { AuditView } from '@/features/logs';

interface AuditPageProps {
  searchParams: Promise<{ ref?: string }>;
}

export default async function AuditPage({ searchParams }: AuditPageProps) {
  const { ref } = await searchParams;

  return (
    <Suspense fallback={<div className="p-8 text-center text-xs text-textMuted">Loading audit lookup...</div>}>
      <AuditView initialRef={ref} />
    </Suspense>
  );
}
