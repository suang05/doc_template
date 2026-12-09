'use client';

import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useAuthContext } from '@/contexts/AuthContext';
import { ApiError } from '@/lib/api/client';
import type { GenerateDocumentRequest } from '@/lib/api/types';
import { documentsApi } from '../api/documents.api';

export function useDocumentVersions(documentId: string | null) {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'document-versions', documentId],
    queryFn: () => documentsApi.listVersions(documentId ?? ''),
    enabled: Boolean(tenantId && documentId),
  });
}

export function useDocumentGenerator() {
  const [retryAfterRemaining, setRetryAfterRemaining] = useState(0);

  useEffect(() => {
    if (retryAfterRemaining <= 0) return;
    const timer = setTimeout(() => setRetryAfterRemaining((s) => Math.max(0, s - 1)), 1000);
    return () => clearTimeout(timer);
  }, [retryAfterRemaining]);

  const generateMutation = useMutation({
    mutationFn: ({
      body,
      idempotencyKey,
    }: {
      body: GenerateDocumentRequest;
      idempotencyKey: string;
    }) => documentsApi.generate(body, idempotencyKey),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 429 && err.retryAfterSeconds) {
        setRetryAfterRemaining(err.retryAfterSeconds);
      }
    },
  });

  return {
    generateMutation,
    retryAfterRemaining,
  };
}
