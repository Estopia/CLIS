import type { Metadata } from 'next';
import { ModulePlaceholder } from '@/components/common/ModulePlaceholder';

export const metadata: Metadata = { title: { absolute: 'Blood Bank | CLIS' } };

export default function BloodBankPage() {
  return <ModulePlaceholder moduleId="bloodBank" />;
}
