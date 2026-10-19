import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Orders | CLIS' } };

export default function OrdersPage() {
  return <ModulePlaceholder moduleId="orders" />;
}
