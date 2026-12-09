import { z } from 'zod';
import { systemRoles } from '@/constants/domain';

export const createTenantFormSchema = z.object({
  slug: z
    .string()
    .trim()
    .min(2, 'Slug ต้องยาวอย่างน้อย 2 ตัวอักษร')
    .max(64, 'Slug ต้องไม่เกิน 64 ตัวอักษร')
    .regex(/^[a-z0-9]+(?:-[a-z0-9]+)*$/, 'ใช้ได้เฉพาะตัวพิมพ์เล็ก ตัวเลข และขีดกลาง (-)'),
  name: z.string().trim().min(2, 'กรุณาระบุชื่อองค์กร').max(150),
});

export const tenantQuotaFormSchema = z.object({
  maxTemplatesPerTenant: z.coerce.number().int().min(1, 'ต้องมากกว่า 0'),
  maxDocumentsPerMonth: z.coerce.number().int().min(1, 'ต้องมากกว่า 0'),
  maxBatchItems: z.coerce.number().int().min(1).max(500),
  maxStorageMb: z.coerce.number().int().min(1, 'ต้องอย่างน้อย 1 MB'),
  retentionDays: z.coerce.number().int().min(1).max(3650),
});

export const createManagementUserFormSchema = z.object({
  email: z.string().trim().email('รูปแบบอีเมลไม่ถูกต้อง'),
  displayName: z.string().trim().min(2, 'กรุณาระบุชื่อแสดงผล').max(120),
  password: z.string().min(8, 'รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร'),
  systemRole: z.enum(systemRoles),
});
