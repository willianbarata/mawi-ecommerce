import { goto } from './helpers';
import { expect, test, type Page } from '@playwright/test';

const api = '/api/bff/api/v1';

async function post(page: Page, path: string, data: unknown): Promise<string> {
  const r = await page.request.post(`${api}${path}`, { data });
  expect(r.status(), await r.text()).toBe(201);
  return r.json();
}

test.beforeEach(async ({ page }) => {
  const email = `pre${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Bar Preços ${Date.now()}`, profileCode: 'retail', ownerName: 'Dono', email, password: 'Senha123' },
  });
  expect(response.status()).toBe(201);
});

test('CA-CAT-02 cria leve 3 pague 2 pela tela e o simulador dá R$ 10 de desconto', async ({ page }) => {
  const beers = await post(page, '/catalog/categories', { name: 'Cervejas', order: 0 });
  await post(page, '/catalog/items', { type: 'Product', name: 'Cerveja Lata', sku: `C${Date.now()}`, price: 10, unit: 'UN', categoryId: beers });

  await goto(page, '/catalogo/promocoes/novo');
  await expect(async () => {
    await page.getByLabel('Nome da promoção').fill('Leve 3 pague 2');
    await expect(page.getByLabel('Nome da promoção')).toHaveValue('Leve 3 pague 2', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('Tipo').click();
  await page.getByRole('option', { name: 'Leve X pague Y' }).click();
  await page.getByLabel('Categorias').click();
  await page.getByRole('option', { name: 'Cervejas' }).click();
  await page.keyboard.press('Escape');
  await page.getByRole('button', { name: 'Salvar promoção' }).click();
  await page.waitForURL(/\/catalogo\/promocoes$/);
  await expect(page.getByText('Leve 3 pague 2').first()).toBeVisible();

  await expect(async () => {
    await page.getByLabel('Adicionar item ao carrinho').fill('cerveja');
    await page.getByRole('option', { name: /Cerveja Lata/ }).click({ timeout: 3000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('Qtd.').fill('3');
  await page.getByRole('button', { name: 'Calcular' }).click();
  const quote = page.getByTestId('quote');
  await expect(quote.getByText(/desconto R\$\s?10,00/)).toBeVisible();
  await expect(quote.getByText(/Total R\$\s?20,00/)).toBeVisible();
});

test('tabela de revenda com preço por quantidade', async ({ page }) => {
  const id = await post(page, '/catalog/items', { type: 'Product', name: 'Óleo 1L', sku: `O${Date.now()}`, price: 20, unit: 'UN' });

  await goto(page, '/catalogo/precos/novo');
  await expect(async () => {
    await page.getByLabel('Nome da tabela').fill('Revenda');
    await expect(page.getByLabel('Nome da tabela')).toHaveValue('Revenda', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('Vale para').click();
  await page.getByRole('option', { name: 'Clientes com uma etiqueta' }).click();
  await page.getByLabel('Etiqueta do cliente').fill('revenda');
  await expect(async () => {
    await page.getByLabel('Adicionar item').fill('óleo');
    await page.getByRole('option', { name: /Óleo 1L/ }).click({ timeout: 3000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('Preço', { exact: true }).fill('1700');
  await page.getByRole('button', { name: 'Salvar tabela' }).click();
  await page.waitForURL(/\/catalogo\/precos$/);
  await expect(page.getByText('Clientes com a etiqueta "revenda"')).toBeVisible();

  const quote = await (await page.request.post(`${api}/catalog/pricing/quote`, { data: { customerTags: ['revenda'], lines: [{ itemId: id, variantId: null, quantity: 2 }] } })).json();
  expect(quote.total).toBe(34);
});
