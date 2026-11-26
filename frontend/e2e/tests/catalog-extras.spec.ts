import { goto } from './helpers';
import { expect, test, type Page } from '@playwright/test';

const api = '/api/bff/api/v1';

async function post(page: Page, path: string, data: unknown): Promise<string> {
  const r = await page.request.post(`${api}${path}`, { data });
  expect(r.status(), await r.text()).toBe(201);
  return r.json();
}

test.beforeEach(async ({ page }) => {
  const email = `ext${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Pizzaria Extra ${Date.now()}`, profileCode: 'retail', ownerName: 'Dono', email, password: 'Senha123' },
  });
  expect(response.status()).toBe(201);
});

test('F2-FE-04 cria grupo de complementos e vincula ao item', async ({ page }) => {
  const id = await post(page, '/catalog/items', { type: 'Product', name: 'Pizza Calabresa', sku: `PZ${Date.now()}`, price: 50, unit: 'UN' });

  await goto(page, '/catalogo/complementos');
  await page.getByRole('button', { name: 'Novo grupo' }).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Nome do grupo').fill('Borda recheada');
  await dialog.getByLabel('Opção', { exact: true }).first().fill('Catupiry');
  await dialog.getByLabel('Acréscimo').first().fill('8,00');
  await dialog.getByRole('button', { name: 'Adicionar opção' }).click();
  await dialog.getByLabel('Opção', { exact: true }).nth(1).fill('Cheddar');
  await dialog.getByLabel('Acréscimo').nth(1).fill('9,00');
  await dialog.getByRole('button', { name: 'Salvar' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText('Borda recheada').first()).toBeVisible();
  await expect(page.getByText(/Opcional · escolha até 1/).first()).toBeVisible();

  await goto(page, `/catalogo/${id}`);
  await page.getByRole('tab', { name: 'Complementos' }).click();
  await page.getByRole('checkbox', { name: 'Borda recheada' }).check();
  await page.getByRole('button', { name: 'Salvar' }).click();
  await expect(page.getByText('Alterações salvas.')).toBeVisible();

  const item = await (await page.request.get(`${api}/catalog/items/${id}`)).json();
  expect(item.modifierGroupIds).toHaveLength(1);
});

test('F2-BE-12 gera PDF de etiquetas a partir da ficha do item', async ({ page }) => {
  const id = await post(page, '/catalog/items', { type: 'Product', name: 'Camiseta Básica', sku: `CB${Date.now()}`, price: 59.9, unit: 'UN', barcodes: ['7894900011517'] });

  await goto(page, `/catalogo/etiquetas?item=${id}`);
  await expect(page.getByText('Camiseta Básica')).toBeVisible();
  await page.getByRole('button', { name: /Folha A4/ }).click();
  await page.getByRole('textbox', { name: 'Etiquetas', exact: true }).last().fill('3');
  await expect(page.getByText('3 etiquetas · 1 folha')).toBeVisible();

  page.on('popup', (popup) => popup.close().catch(() => undefined));
  const [response] = await Promise.all([
    page.waitForResponse((r) => r.url().includes('/catalog/labels') && r.request().method() === 'POST'),
    page.getByRole('button', { name: 'Gerar PDF' }).click(),
  ]);
  expect(response.status()).toBe(200);
  expect(response.headers()['content-type']).toContain('application/pdf');
  expect((await response.body()).subarray(0, 5).toString()).toBe('%PDF-');
});
