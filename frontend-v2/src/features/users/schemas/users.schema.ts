import { z } from 'zod';
import { tenantRoles } from '@/constants/domain';

export const addTenantUserFormSchema = z.object({
  email: z.string().trim().email('รูปแบบอีเมลไม่ถูกต้อง'),
  tenantRole: z.enum(tenantRoles),
  displayName: z.string().trim().max(120).optional(),
  initialPassword: z.string().optional(),
});
