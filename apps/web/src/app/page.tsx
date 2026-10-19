import type { Metadata } from 'next';
import Link from 'next/link';
import { Suspense } from 'react';
import { AccessSummary } from '@/components/common/AccessSummary';

export const metadata: Metadata = { title: { absolute: 'Dashboard | CLIS' } };

const workspace = [
  ['Orders', '/orders'],
  ['Specimens', '/specimens'],
  ['Worklists', '/worklists'],
  ['Results', '/results'],
  ['Validation', '/validation'],
  ['Reports', '/reports'],
] as const;

export default function DashboardPage() {
  return (
    <>
      <h1>Dashboard</h1>
      <p className="page-description">
        No laboratory is connected. Clinical workflows are unavailable.
      </p>
      <section aria-labelledby="workspace-status-heading" className="workspace-section">
        <h2 id="workspace-status-heading">Workspace status</h2>
        <Suspense fallback={<p role="status">Checking local access configuration...</p>}>
          <AccessSummary />
        </Suspense>
        <Link href="/administration" className="workspace-link">
          Review access readiness
        </Link>
      </section>
      <section aria-labelledby="workspace-modules-heading" className="workspace-section">
        <h2 id="workspace-modules-heading">Laboratory workspace</h2>
        <ul className="workspace-modules">
          {workspace.map(([title, href]) => (
            <li key={href}>
              <Link href={href}>
                <span>{title}</span>
                <span className="module-state">Not implemented</span>
              </Link>
            </li>
          ))}
        </ul>
      </section>
    </>
  );
}
