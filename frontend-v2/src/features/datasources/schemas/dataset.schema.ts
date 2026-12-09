import { z } from 'zod';

export const datasetFormSchema = z.object({
  dataConnectionId: z.string().uuid('กรุณาเลือก Data Connection'),
  alias: z
    .string()
    .trim()
    .min(2, 'Alias ต้องยาวอย่างน้อย 2 ตัวอักษร')
    .max(64)
    .regex(/^[a-zA-Z_][a-zA-Z0-9_]*$/, 'ใช้ตัวอักษร ตัวเลข หรือ _ และห้ามขึ้นต้นด้วยตัวเลข'),
  name: z.string().trim().min(2, 'กรุณาระบุชื่อ Dataset').max(120),
  sqlQueryTemplate: z.string().trim().min(10, 'กรุณาระบุคำสั่ง SQL SELECT แบบ parameterized'),
  parameterSchema: z.string().optional(),
  cacheTtlSeconds: z.coerce.number().int().min(0, 'ต้อง >= 0').max(86400, 'ต้อง <= 86400'),
});
