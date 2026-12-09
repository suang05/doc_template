import { RequireRole } from '@/components/ui/RequireRole';
import { UploadTemplateView } from '@/features/templates';

export default function UploadTemplatePage() {
  return (
    <RequireRole minRole="Author">
      <UploadTemplateView />
    </RequireRole>
  );
}
