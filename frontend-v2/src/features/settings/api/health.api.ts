import { apiClient, buildTypedApiUrl } from '@/lib/api/client';
import type { HealthLiveResponse, HealthReadyResponse } from '@/lib/api/types';

export const healthApi = {
  live: () => apiClient<HealthLiveResponse>(buildTypedApiUrl('/health/live')),
  ready: () => apiClient<HealthReadyResponse>(buildTypedApiUrl('/health/ready')),
};
