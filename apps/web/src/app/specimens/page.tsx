import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Specimens | CLIS' } };

export default function SpecimensPage() {
  return <ModulePlaceholder moduleId="specimens" />;
}
