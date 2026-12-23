import { goto } from './helpers';
import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  const email = `cat${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Loja Catálogo ${Date.now()}`, profileCode: 'retail', ownerName: 'Dono', email, password: 'Senha123' },
  });
  expect(response.status()).toBe(201);
});

test('importa planilha e encontra item buscando sem acento', async ({ page }) => {
  await goto(page, '/catalogo/importar');
  const csv = 'nome;sku;preco;unidade;categoria\nAçaí 500ml;ACAI500;20,00;UN;Sobremesas\nÁgua Mineral;AGUA;3,50;UN;Bebidas\nSem preço;X;;UN;\n';
  await expect(async () => {
    await page.getByLabel('Conteúdo do CSV').fill(csv);
    await expect(page.getByLabel('Conteúdo do CSV')).toHaveValue(csv, { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Conferir', exact: true }).click();
  await expect(page.getByText('Nada foi gravado ainda.')).toBeVisible();
  await expect(page.getByText('Linha 4')).toBeVisible();
  await page.getByRole('button', { name: 'Importar 2 produto(s)' }).click();
  await expect(page.getByText('2 criados, 0 atualizados, 1 com erro.')).toBeVisible();
  await expect(page.getByText('Linha 4')).toBeVisible();

  await goto(page, '/catalogo');
  await expect(async () => {
    await page.getByRole('searchbox').fill('acai');
    await expect(page.getByText('Água Mineral')).toHaveCount(0, { timeout: 3000 });
  }).toPass({ timeout: 30_000 });
  await expect(page.getByText('Açaí 500ml')).toBeVisible();
});

test('cadastra item pelo formulário em abas', async ({ page }) => {
  await goto(page, '/catalogo/novo');
  await expect(async () => {
    await page.getByLabel('Nome').fill('Camiseta Básica');
    await expect(page.getByLabel('Nome')).toHaveValue('Camiseta Básica', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('SKU / código').fill('camiseta');
  await page.getByRole('tab', { name: 'Preços' }).click();
  await page.getByLabel('Preço de venda').fill('5990');
  await page.getByRole('button', { name: 'Salvar' }).click();
  await page.waitForURL(/\/catalogo\/[0-9a-f-]{36}$/, { timeout: 30_000 });
  await expect(page.getByRole('heading', { name: 'Camiseta Básica' })).toBeVisible();
  await expect(page.getByText('Produto · CAMISETA')).toBeVisible();
});

test('RN-CAT-05 envia foto na aba Imagens e a miniatura aparece na lista', async ({ page }) => {
  // PNG 1x1 vermelho.
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==', 'base64');
  await goto(page, '/catalogo/novo');
  await expect(async () => {
    await page.getByLabel('Nome').fill('Caneca com foto');
    await expect(page.getByLabel('Nome')).toHaveValue('Caneca com foto', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Salvar' }).click();
  await page.waitForURL(/\/catalogo\/[0-9a-f-]{36}$/, { timeout: 30_000 });

  await page.getByRole('tab', { name: 'Imagens' }).click();
  await page.locator('input[type=file][accept^="image"]').setInputFiles({ name: 'caneca.png', mimeType: 'image/png', buffer: png });
  const img = page.locator('img[src*="medium.webp"]');
  await expect(img).toBeVisible({ timeout: 30_000 });
  await expect.poll(() => img.evaluate((el: HTMLImageElement) => el.naturalWidth)).toBeGreaterThan(0);
  await page.getByRole('button', { name: 'Salvar' }).click();
  await expect(page.getByText('Alterações salvas.')).toBeVisible();

  await goto(page, '/catalogo');
  await expect(page.locator('img[src*="thumb.webp"]').first()).toBeVisible({ timeout: 30_000 });
});

test('F2-QA-03 cadastra produto com grade e foto pelo celular', async ({ page, isMobile }) => {
  test.skip(!isMobile, 'Fluxo pensado para o celular (projeto mobile).');
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==', 'base64');

  await goto(page, '/catalogo/novo');
  await expect(async () => {
    await page.getByLabel('Nome').fill('Camiseta Grade');
    await expect(page.getByLabel('Nome')).toHaveValue('Camiseta Grade', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('SKU / código').fill('cgrade');
  await page.getByRole('button', { name: 'Salvar' }).click();
  await page.waitForURL(/\/catalogo\/[0-9a-f-]{36}$/, { timeout: 30_000 });
  const id = page.url().split('/').pop()!;

  // Grade Tamanho (P, M, G) × Cor (Azul, Preto) = 6 variações com SKU derivado (CA-CAT-01).
  await page.getByRole('tab', { name: 'Variações' }).click();
  await page.getByLabel('Valores').nth(1).fill('Azul, Preto');
  await page.getByRole('button', { name: 'Gerar grade' }).click();
  await expect(page.getByText('G / Preto')).toBeVisible({ timeout: 15_000 });
  await expect(page.getByText('CGRADE-P-AZU')).toBeVisible();

  await page.getByRole('tab', { name: 'Imagens' }).click();
  await page.locator('input[type=file][accept^="image"]').setInputFiles({ name: 'camiseta.png', mimeType: 'image/png', buffer: png });
  await expect(page.locator('img[src*="medium.webp"]')).toBeVisible({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Salvar' }).click();
  await expect(page.getByText('Alterações salvas.')).toBeVisible();

  const item = await (await page.request.get(`/api/bff/api/v1/catalog/items/${id}`)).json();
  expect(item.variants).toHaveLength(6);
  expect(item.images).toHaveLength(1);
});
