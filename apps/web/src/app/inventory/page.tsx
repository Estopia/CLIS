import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Inventory | CLIS' } };

export default function InventoryPage() {
  return <ModulePlaceholder moduleId="inventory" />;
}
