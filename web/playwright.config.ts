import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: 'e2e',
  use: { baseURL: 'http://localhost:5080', locale: 'pt-PT', timezoneId: 'Europe/Lisbon', trace: 'retain-on-failure' },
  webServer: { command: 'dotnet run --project ../src/Condomix.Api', url: 'http://localhost:5080/health', reuseExistingServer: !process.env.CI, timeout: 120_000 },
})
