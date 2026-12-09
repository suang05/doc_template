'use client';

import { RouteErrorFallback } from '@/components/ui/RouteBoundaryStates';

export default function WorkspaceError({
  error,
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  return <RouteErrorFallback error={error} reset={reset} />;
}
