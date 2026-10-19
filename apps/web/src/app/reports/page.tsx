import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Reports | CLIS' } };

export default function ReportsPage() {
  return <ModulePlaceholder moduleId="reports" />;
}
