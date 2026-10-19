import type { Metadata } from 'next';

export const metadata: Metadata = { title: { absolute: 'Dashboard | CLIS' } };

const metrics = [
  ['Samples today', '0'],
  ['Pending validation', '0'],
  ['Critical results', '0'],
  ['Analyzer status', 'No analyzers connected'],
  ['QC', 'No QC data'],
] as const;

export default function DashboardPage() {
  return (
    <>
      <h1>Dashboard</h1>
      <p className="page-description">
        Static development overview. Values below are placeholders, not live operational indicators.
      </p>
      <dl className="metrics" aria-label="Static development state">
        {metrics.map(([label, value]) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd>{value}</dd>
          </div>
        ))}
      </dl>
    </>
  );
}
