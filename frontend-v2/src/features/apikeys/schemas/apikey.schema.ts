import { z } from 'zod';
import { apiKeyScopes } from '@/constants/domain';

export const createApiKeyFormSchema = z.object({
  name: z.string().trim().min(2, 'กรุณาระบุชื่อ API Key').max(120),
  scope: z.enum(apiKeyScopes),
  expiresAt: z.string().optional(),
});
