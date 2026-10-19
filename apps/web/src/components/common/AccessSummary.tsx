import 'server-only';
import { connection } from 'next/server';
import { authenticationReadiness } from '@/lib/auth/handlers';

export async function AccessSummary() {
  await connection();
  const status = authenticationReadiness();
  const entries = [
    ['Authentication', status === 'disabled' ? 'Disabled' : 'Unavailable'],
    ['Laboratory', 'Not selected'],
    ['Laboratory access', 'Unavailable'],
    ['Data mode', 'Synthetic only'],
  ];

  return (
    <dl className="access-status" aria-label="Local access status">
      {entries.map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}
