import { RequireRole } from '@/components/ui/RequireRole';
import { GeneratorView } from '@/features/generator';

export default function GeneratorPage() {
  return (
    <RequireRole minRole="Viewer">
      <GeneratorView />
    </RequireRole>
  );
}
