import { z } from 'zod';
import { databaseProviders } from '@/constants/domain';

export const createDataConnectionFormSchema = z.object({
  name: z.string().trim().min(2, 'กรุณาระบุชื่อการเชื่อมต่อ').max(120),
  provider: z.enum(databaseProviders),
  connectionString: z.string().trim().min(5, 'กรุณาระบุ Connection String'),
});

export const updateDataConnectionFormSchema = z.object({
  name: z.string().trim().min(2, 'กรุณาระบุชื่อการเชื่อมต่อ').max(120),
  provider: z.enum(databaseProviders),
  connectionString: z.string().optional(),
  isActive: z.boolean(),
});
