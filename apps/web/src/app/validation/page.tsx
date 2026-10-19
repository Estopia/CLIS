import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Validation | CLIS' } };

export default function ValidationPage() {
  return <ModulePlaceholder moduleId="validation" />;
}
