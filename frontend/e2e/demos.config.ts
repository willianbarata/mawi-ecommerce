import { defineConfig } from '@playwright/test';

/**
 * Gravação das demonstrações (não são testes de regressão): `npx playwright test -c demos.config.ts cardapio`.
 * Pré-requisitos: API (5080), painel (3000) e vitrine (3001) no ar e o seed de demonstração aplicado.
 * Depois: `node demos/compose.mjs cardapio` monta o MP4 final em demos/out/.
 */
export default defineConfig({
  testDir: './demos',
  testMatch: '*.demo.ts',
  timeout: 10 * 60_000,
  expect: { timeout: 20_000 },
  workers: 1,
  retries: 0,
  reporter: [['list']],
  use: { browserName: 'chromium', headless: true, actionTimeout: 20_000, launchOptions: { args: ['--lang=pt-BR'] } },
});
