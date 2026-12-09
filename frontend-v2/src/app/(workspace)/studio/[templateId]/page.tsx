import { RequireRole } from '@/components/ui/RequireRole';
import { TemplateStudioView } from '@/features/studio';

export default async function StudioTemplatePage({
  params,
}: {
  params: Promise<{ templateId: string }>;
}) {
  const { templateId } = await params;
  return (
    <RequireRole minRole="Author">
      <TemplateStudioView templateId={templateId} />
    </RequireRole>
  );
}
