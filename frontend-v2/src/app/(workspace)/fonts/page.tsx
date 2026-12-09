import { RequireRole } from '@/components/ui/RequireRole';
import { FontsView } from '@/features/fonts';

export default function FontsPage() {
  return (
    <RequireRole minRole="Author">
      <FontsView />
    </RequireRole>
  );
}
