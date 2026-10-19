import type { Metadata } from 'next';
import Link from 'next/link';

export const metadata: Metadata = { title: { absolute: 'Page not found | CLIS' } };

export default function NotFound() {
  return (
    <>
      <h1>Page not found</h1>
      <p className="page-description">This address does not match a CLIS module.</p>
      <Link href="/">Return to dashboard</Link>
    </>
  );
}
