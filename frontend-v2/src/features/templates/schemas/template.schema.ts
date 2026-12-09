import { z } from 'zod';

export const quickCreateHtmlTemplateFormSchema = z.object({
  slug: z
    .string()
    .trim()
    .min(2, 'Slug ต้องยาวอย่างน้อย 2 ตัวอักษร')
    .max(64)
    .regex(/^[a-z0-9]+(?:-[a-z0-9]+)*$/, 'ใช้ได้เฉพาะตัวพิมพ์เล็ก ตัวเลข และขีดกลาง (-)'),
  name: z.string().trim().min(2, 'กรุณาระบุชื่อแม่แบบ').max(150),
  category: z.string().trim().max(64).optional(),
});
