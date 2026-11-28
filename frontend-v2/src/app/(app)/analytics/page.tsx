import type { Metadata } from 'next';
import { RequireRole } from '@/components/ui/RequireRole';
import { AnalyticsView } from '@/features/analytics';

export const metadata: Metadata = {
  title: 'Analytics & Telemetry — SMK Document Platform',
  description: 'Document generation throughput, error rates, and system performance metrics',
};

export default function AnalyticsPage() {
  return (
    <RequireRole role="Admin">
      <AnalyticsView />
    </RequireRole>
  );
}
