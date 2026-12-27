import { defineConfig, devices } from '@playwright/test';

const e2ePassword = process.env.E2E_DEMO_PASSWORD || 'E2eOnly!RiskOps2026#';
const pwChannel = process.env.PW_CHANNEL !== undefined ? (process.env.PW_CHANNEL || undefined) : 'msedge';
const webPort = process.env.E2E_WEB_PORT || '5173';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 45_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['html', { outputFolder: 'playwright-report', open: 'never' }]],
  use: {
    baseURL: `http://localhost:${webPort}`,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    acceptDownloads: true,
  },
  projects: [
    {
      name: 'desktop-edge',
      use: { ...devices['Desktop Edge'], ...(pwChannel ? { channel: pwChannel } : {}), viewport: { width: 1440, height: 900 } },
    },
  ],
  webServer: [
    {
      command: 'dotnet run --project ../tests/RiskOps.E2eHost/RiskOps.E2eHost.csproj --no-launch-profile',
      url: 'http://127.0.0.1:5119/health/live',
      reuseExistingServer: false,
      timeout: 120_000,
      env: {
        E2E_API_PORT: '5119',
        E2E_DEMO_PASSWORD: e2ePassword,
      },
    },
    {
      command: `npm run dev -- --port ${webPort}`,
      url: `http://localhost:${webPort}`,
      reuseExistingServer: false,
      timeout: 60_000,
    },
  ],
});
