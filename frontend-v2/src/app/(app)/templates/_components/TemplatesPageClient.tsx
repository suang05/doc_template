'use client';

import React from 'react';
import { useRouter } from 'next/navigation';
import { RequireRole } from '@/components/ui/RequireRole';
import { TemplatesView } from '@/features/templates';

export function TemplatesPageClient() {
  const router = useRouter();

  return (
    <RequireRole role="Developer">
      <TemplatesView
        onOpenStudio={(templateId) => router.push(`/studio/${templateId}`)}
        onOpenMapping={(templateId) => router.push(`/mapping?templateId=${templateId}`)}
        onOpenGenerator={(slug) => router.push(`/generator?slug=${encodeURIComponent(slug)}`)}
        onOpenVersionHistory={(templateId) =>
          router.push(`/version-history?templateId=${encodeURIComponent(templateId)}`)
        }
        onNavigateUpload={() => router.push('/upload')}
      />
    </RequireRole>
  );
}
