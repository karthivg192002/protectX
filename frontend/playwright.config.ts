import { type Project, defineConfig, devices } from '@playwright/test';

// Run through scripts/test-database.sh Browser.Tests, which starts the API and sets these variables.
const web = process.env['PROTECTZ_WEB'] ?? 'http://localhost:4300';

const browsers: Record<string, Project> = {
  chromium: { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
  firefox: { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
  webkit: { name: 'webkit', use: { ...devices['Desktop Safari'] } },
};

export default defineConfig({
  testDir: 'e2e',
  outputDir: 'test-results',
  fullyParallel: false,
  workers: 1,
  timeout: 90_000,
  expect: { timeout: 10_000 },
  reporter: [['list']],
  // PROTECTZ_E2E_DARK=1 runs the same checks on a computer set to dark mode, where the page must stay readable.
  use: { baseURL: web, colorScheme: process.env['PROTECTZ_E2E_DARK'] ? 'dark' : 'light', ignoreHTTPSErrors: web.startsWith('https'), trace: 'retain-on-failure', screenshot: 'only-on-failure' },
  // One browser per run, because the journeys share accounts. PROTECTZ_E2E_BROWSER: chromium, firefox or webkit (Safari's engine).
  projects: [browsers[process.env['PROTECTZ_E2E_BROWSER'] ?? 'chromium']!],
  webServer: {
    command: `npx ng serve --port ${new URL(web).port} --no-hmr${web.startsWith('https') ? ' --ssl' : ''}`,
    ignoreHTTPSErrors: true,
    url: web,
    reuseExistingServer: false,
    timeout: 180_000,
    env: { PROTECTZ_API: process.env['PROTECTZ_API'] ?? 'http://localhost:5080' },
  },
});
