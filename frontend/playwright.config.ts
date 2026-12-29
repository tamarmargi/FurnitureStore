import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests (T-62, D83): the real site (ng serve) and API against a separate test database, with a fake
 * Nedarim Plus server and a fake payment window. Run with "npm run e2e"; the servers start and stop by themselves.
 */
export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.e2e.ts',
  fullyParallel: false,
  workers: 1,
  retries: process.env['CI'] ? 1 : 0,
  timeout: 90_000,
  expect: { timeout: 15_000 },
  reporter: process.env['CI'] ? [['github'], ['html', { open: 'never' }]] : [['list']],
  use: {
    baseURL: 'http://localhost:4300',
    locale: 'he-IL',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      command: 'node e2e/servers/fake-nedarim.mjs',
      url: 'http://localhost:4398/health',
      reuseExistingServer: false,
    },
    {
      command: 'node e2e/servers/start-api.mjs',
      url: 'http://localhost:5381/api/health',
      timeout: 300_000,
      reuseExistingServer: false,
      // The API log in CI helps when a test fails only there; locally it would drown the test output.
      stdout: process.env['CI'] ? 'pipe' : 'ignore',
    },
    {
      command: 'npx ng serve --port 4300 --proxy-config e2e/servers/proxy.e2e.json',
      url: 'http://localhost:4300',
      timeout: 300_000,
      reuseExistingServer: false,
      env: { API_BASE_URL: 'http://localhost:5381' },
    },
  ],
});
