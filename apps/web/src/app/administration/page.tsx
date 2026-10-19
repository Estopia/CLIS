import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Administration | CLIS' } };

export default function AdministrationPage() {
  return <ModulePlaceholder moduleId="administration" />;
}
