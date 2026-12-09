import { RequireRole } from '@/components/ui/RequireRole';
import { AuditView } from '@/features/logs';

export default function AuditLogsPage() {
  return (
    <RequireRole minRole="Admin">
      <AuditView />
    </RequireRole>
  );
}
