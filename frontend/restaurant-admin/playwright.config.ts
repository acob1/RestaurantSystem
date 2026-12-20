import { defineConfig, devices } from '@playwright/test';
// Started by scripts/e2e.mjs, which provides a disposable database, the real API and a stand-in for image storage.
export default defineConfig({
  testDir: './e2e', workers: 1, fullyParallel: false, forbidOnly: !!process.env['CI'], reporter: [['list']],
  use: { baseURL: 'http://127.0.0.1:4300', trace: 'retain-on-failure', screenshot: 'only-on-failure', ...(process.env['PLAYWRIGHT_CHROME_CHANNEL'] ? { channel: 'chrome' } : {}) },
  webServer: { command: 'npx ng serve --host 127.0.0.1 --port 4300 --proxy-config proxy.conf.mjs', url: 'http://127.0.0.1:4300', reuseExistingServer: false, timeout: 180_000 },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }, { name: 'mobile', use: { ...devices['Pixel 7'] } }]
});
