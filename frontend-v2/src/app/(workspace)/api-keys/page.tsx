import { RequireRole } from '@/components/ui/RequireRole';
import { ApiKeysView } from '@/features/apikeys';

export default function ApiKeysPage() {
  return (
    <RequireRole minRole="Admin">
      <ApiKeysView />
    </RequireRole>
  );
}
