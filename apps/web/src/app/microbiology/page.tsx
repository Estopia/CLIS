import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Microbiology | CLIS' } };

export default function MicrobiologyPage() {
  return <ModulePlaceholder moduleId="microbiology" />;
}
