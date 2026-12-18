import { defineConfig, devices } from '@playwright/test';

const e2ePassword = process.env.E2E_DEMO_PASSWORD || 'E2eOnly!RiskOps2026#';
const pwChannel = process.env.PW_CHANNEL !== undefined ? (process.env.PW_CHANNEL || undefined) : 'msedge';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 45_000,
  expect: { timeout: 10_000 },
  reporter: [['list']],
  use: {
    baseURL: 'http://localhost:5173',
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
      command: 'npm run dev',
      url: 'http://localhost:5173',
      reuseExistingServer: false,
      timeout: 60_000,
    },
  ],
});
