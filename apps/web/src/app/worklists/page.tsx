import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Worklists | CLIS' } };

export default function WorklistsPage() {
  return <ModulePlaceholder moduleId="worklists" />;
}
