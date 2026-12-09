'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuthContext } from '@/contexts/AuthContext';
import { fontsApi } from '../api/fonts.api';

export function useFonts() {
  const { tenantId } = useAuthContext();
  return useQuery({
    queryKey: ['tenant', tenantId, 'fonts'],
    queryFn: () => fontsApi.list(),
    enabled: Boolean(tenantId),
  });
}

export function useFontMutations() {
  const { tenantId } = useAuthContext();
  const qc = useQueryClient();
  const invalidate = () => qc.invalidateQueries({ queryKey: ['tenant', tenantId, 'fonts'] });

  const uploadFont = useMutation({
    mutationFn: (formData: FormData) => fontsApi.upload(formData),
    onSuccess: invalidate,
  });

  const deleteFont = useMutation({
    mutationFn: (id: string) => fontsApi.remove(id),
    onSuccess: invalidate,
  });

  return { uploadFont, deleteFont };
}
