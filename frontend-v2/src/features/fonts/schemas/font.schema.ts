import { z } from 'zod';

export const fontUploadFormSchema = z.object({
  slug: z
    .string()
    .trim()
    .min(2, 'Slug ต้องยาวอย่างน้อย 2 ตัวอักษร')
    .max(64)
    .regex(/^[a-z0-9]+(?:-[a-z0-9]+)*$/, 'ใช้ได้เฉพาะตัวพิมพ์เล็ก ตัวเลข และขีดกลาง (-)'),
  familyName: z.string().trim().min(1, 'กรุณาระบุชื่อ Font Family').max(120),
  weight: z.coerce.number().int().min(100, 'น้ำหนัก 100-900').max(900, 'น้ำหนัก 100-900'),
  style: z.enum(['normal', 'italic']),
});
