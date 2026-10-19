import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Results | CLIS' } };

export default function ResultsPage() {
  return <ModulePlaceholder moduleId="results" />;
}
