import { expect, type Page } from '@playwright/test';

/**
 * Navegação resiliente ao modo dev do Next (compilação sob demanda pode disparar um recarregamento
 * que interrompe o page.goto). Em produção a navegação é direta.
 */
export async function goto(page: Page, url: string) {
  await expect(async () => {
    await page.goto(url);
    await page.waitForLoadState('networkidle');
    expect(new URL(page.url()).pathname).toBe(new URL(url, 'http://x').pathname);
  }).toPass({ timeout: 60_000 });
}
