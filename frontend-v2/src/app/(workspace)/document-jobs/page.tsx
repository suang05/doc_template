import { RequireRole } from '@/components/ui/RequireRole';
import { JobsView } from '@/features/jobs';

export default function DocumentJobsPage() {
  return (
    <RequireRole minRole="Viewer">
      <JobsView />
    </RequireRole>
  );
}
