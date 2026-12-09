import { RequireRole } from '@/components/ui/RequireRole';
import { TemplatesView } from '@/features/templates';

export default function TemplatesPage() {
  return (
    <RequireRole minRole="Author">
      <TemplatesView />
    </RequireRole>
  );
}
