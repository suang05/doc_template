import { RequireRole } from '@/components/ui/RequireRole';
import { TemplateStudioView } from '@/features/studio';

export default function StudioIndexPage() {
  return (
    <RequireRole minRole="Author">
      <TemplateStudioView />
    </RequireRole>
  );
}
