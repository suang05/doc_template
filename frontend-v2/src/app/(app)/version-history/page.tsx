import type { Metadata } from 'next';
import { Suspense } from 'react';
import { VersionHistoryPageClient } from './_components/VersionHistoryPageClient';

interface VersionHistoryPageProps {
  searchParams: Promise<{ templateId?: string }>;
}

export const metadata: Metadata = {
  title: 'Version History — SMK Document Platform',
  description: 'Revision inspection and rollback for enterprise document templates',
};

export default async function VersionHistoryPage({ searchParams }: VersionHistoryPageProps) {
  const { templateId } = await searchParams;

  return (
    <Suspense fallback={<div className="p-8 text-center text-xs text-textMuted">Loading version history...</div>}>
      <VersionHistoryPageClient initialTemplateId={templateId} />
    </Suspense>
  );
}
