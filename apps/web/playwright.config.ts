import { defineConfig } from '@playwright/test';

const port = Number(process.env.CLIS_E2E_PORT ?? 4173);
const baseURL = `http://127.0.0.1:${port}`;

export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: 'list',
  use: { baseURL, browserName: 'chromium', trace: 'retain-on-failure' },
  webServer: {
    command: `pnpm start --hostname 127.0.0.1 --port ${port}`,
    url: baseURL,
    reuseExistingServer: false,
    timeout: 60_000,
    gracefulShutdown: { signal: 'SIGTERM', timeout: 5_000 },
    env: {
      NEXT_TELEMETRY_DISABLED: '1',
      IBM_TELEMETRY_DISABLED: 'true',
      CLIS_AUTH_ENABLED: 'false',
    },
  },
});
