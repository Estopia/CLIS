import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Analyzers | CLIS' } };

export default function AnalyzersPage() {
  return <ModulePlaceholder moduleId="analyzers" />;
}
