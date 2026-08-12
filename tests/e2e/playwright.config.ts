import { defineConfig, devices } from '@playwright/test'

const baseURL = (process.env.E2E_BASE_URL || 'http://127.0.0.1:8088').replace(/\/$/, '')
const browserChannel = process.env.PW_CHANNEL?.trim()

export default defineConfig({
  testDir: '.',
  testMatch: /(?:^|[\\/])ui(?:-(?:safety|workflows))?\.spec\.ts$/,
  fullyParallel: false,
  workers: 1,
  timeout: 120_000,
  expect: {
    timeout: 90_000,
  },
  reporter: [['list']],
  outputDir: 'test-results',
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: browserChannel ? `chromium-${browserChannel}` : 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        ...(browserChannel ? { channel: browserChannel } : {}),
      },
    },
  ],
})
