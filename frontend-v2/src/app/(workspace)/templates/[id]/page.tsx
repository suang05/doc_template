import { RequireRole } from '@/components/ui/RequireRole';
import { TemplateStudioView } from '@/features/studio';

export default async function TemplateDetailStudioPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <RequireRole minRole="Author">
      <TemplateStudioView templateId={id} />
    </RequireRole>
  );
}
