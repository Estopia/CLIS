import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Analytics | CLIS' } };

export default function AnalyticsPage() {
  return <ModulePlaceholder moduleId="analytics" />;
}
