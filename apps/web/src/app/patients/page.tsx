import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Patients | CLIS' } };

export default function PatientsPage() {
  return <ModulePlaceholder moduleId="patients" />;
}
