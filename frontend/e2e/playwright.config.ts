import { defineConfig, devices } from '@playwright/test';

/**
 * E2E dos fluxos críticos (docs/60 §1.2). Sobe a API .NET e o backoffice automaticamente.
 * Pré-requisitos: `docker compose -f infra/docker-compose.yml up -d postgres`, migrações e seed do tenant demo:
 *   dotnet run --project backend/src/Host/Mawi.Api -- migrate
 *   dotnet run --project backend/src/Host/Mawi.Api -- seed --tenant 0193a000-0000-7000-8000-000000000001 --profile pizzaria
 */
export default defineConfig({
  testDir: './tests',
  timeout: 120_000,
  expect: { timeout: 15_000 },
  // Modo dev compila sob demanda: poucos workers evitam timeouts por máquina sobrecarregada.
  workers: process.env.CI ? 2 : 2,
  retries: process.env.CI ? 2 : 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: { baseURL: 'http://localhost:3000', trace: 'retain-on-failure', locale: 'pt-BR', timezoneId: 'America/Sao_Paulo' },
  projects: [
    { name: 'mobile', use: { ...devices['iPhone 13'], browserName: 'webkit' } },
    { name: 'desktop', use: { ...devices['Desktop Chrome'] } },
  ],
  webServer: [
    {
      command: 'dotnet run --project ../../backend/src/Host/Mawi.Api --no-launch-profile',
      url: 'http://localhost:5080/health/ready',
      env: { ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: 'http://localhost:5080' },
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      command: 'pnpm --filter @mawi/backoffice dev',
      cwd: '..',
      url: 'http://localhost:3000/login',
      reuseExistingServer: true,
      timeout: 180_000,
    },
  ],
});
