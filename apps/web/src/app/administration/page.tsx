import type { Metadata } from 'next';
import { Suspense } from 'react';
import { AccessSummary } from '@/components/common/AccessSummary';

export const metadata: Metadata = { title: { absolute: 'Administration | CLIS' } };

export default function AdministrationPage() {
  return (
    <>
      <h1>Administration</h1>
      <p className="page-description">
        Sign-in is unavailable. Access prerequisites remain incomplete.
      </p>
      <section aria-labelledby="access-status-heading" className="workspace-section">
        <h2 id="access-status-heading">Access status</h2>
        <Suspense fallback={<p role="status">Checking local access configuration...</p>}>
          <AccessSummary />
        </Suspense>
      </section>
      <section aria-labelledby="access-prerequisites-heading" className="workspace-section">
        <h2 id="access-prerequisites-heading">Access prerequisites</h2>
        <dl className="readiness-list">
          <div>
            <dt>Client authentication</dt>
            <dd>Private credential not connected</dd>
          </div>
          <div>
            <dt>Server-side sessions</dt>
            <dd>Durable storage not connected</dd>
          </div>
          <div>
            <dt>Laboratory membership</dt>
            <dd>Persistent permissions not implemented</dd>
          </div>
          <div>
            <dt>Connected sign-in</dt>
            <dd>Not verified against Entra</dd>
          </div>
        </dl>
      </section>
    </>
  );
}
