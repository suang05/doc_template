import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type { ApiEnvelope, FontDto } from '@/lib/api/types';

export const fontsApi = {
  list: () => apiClient<ApiEnvelope<FontDto[]>>(buildTypedApiUrl('/api/v1/fonts')),

  upload: (formData: FormData) =>
    apiClient<ApiEnvelope<FontDto>>(buildTypedApiUrl('/api/v1/fonts'), {
      method: 'POST',
      body: formData,
    }),

  remove: (id: string) =>
    apiClient<void>(buildTypedApiUrl('/api/v1/fonts/{id}', { pathParams: { id } }), {
      method: 'DELETE',
    }),
};
