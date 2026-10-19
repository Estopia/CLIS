import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Quality Control | CLIS' } };

export default function QualityControlPage() {
  return <ModulePlaceholder moduleId="qualityControl" />;
}
