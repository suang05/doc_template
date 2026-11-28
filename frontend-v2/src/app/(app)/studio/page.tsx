import type { Metadata } from 'next';
import { StudioIndexClient } from './_components/StudioIndexClient';

export const metadata: Metadata = {
  title: 'Template Studio — SMK Document Platform',
  description: 'Select or create an HTML template to open in Monaco Template Studio',
};

export default function StudioIndexPage() {
  return <StudioIndexClient />;
}
