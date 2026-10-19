import type { Metadata } from 'next';
import '@ibm/plex-sans/css/ibm-plex-sans-default.css';
import '@/styles/globals.scss';
import { ApplicationShell } from '@/components/layout/ApplicationShell';

export const metadata: Metadata = {
  title: { default: 'CLIS', template: '%s | CLIS' },
  description: 'Cloud Laboratory Information System. Early development; not for clinical use.',
};

export default function RootLayout({ children }: LayoutProps<'/'>) {
  return (
    <html lang="en-GB">
      <body>
        <ApplicationShell>{children}</ApplicationShell>
      </body>
    </html>
  );
}
