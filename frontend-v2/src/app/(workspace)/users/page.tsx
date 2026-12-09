import { RequireRole } from '@/components/ui/RequireRole';
import { UsersView } from '@/features/users';

export default function UsersPage() {
  return (
    <RequireRole minRole="Admin">
      <UsersView />
    </RequireRole>
  );
}
