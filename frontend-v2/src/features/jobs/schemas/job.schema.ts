import { z } from 'zod';
import { outputFormats } from '@/constants/domain';

const batchJobItemFormSchema = z.object({
  documentRef: z.string().trim().min(1, 'กรุณาระบุ Document Ref').max(128),
  variablesJson: z.string().default('{}'),
});

export const enqueueBatchJobFormSchema = z.object({
  templateSlug: z.string().trim().min(1, 'กรุณาเลือกแม่แบบ'),
  outputFormat: z.enum(outputFormats),
  bundleAsZip: z.boolean().default(true),
  items: z.array(batchJobItemFormSchema).min(1, 'ต้องมีอย่างน้อย 1 รายการ').max(500, 'สูงสุด 500 รายการ'),
});
