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
  await page.getByRole('button', { name: 'Importar', exact: true }).click();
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
