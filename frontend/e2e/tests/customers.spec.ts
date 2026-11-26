import { goto } from './helpers';
import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  const email = `cli${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Loja Clientes ${Date.now()}`, profileCode: 'retail', ownerName: 'Dono', email, password: 'Senha123' },
  });
  expect(response.status()).toBe(201);
});

test('CA-CUS-01 cadastro rápido no balcão e busca pelo celular formatado', async ({ page }) => {
  await goto(page, '/clientes');
  await expect(page.getByText('Nenhum cliente ainda')).toBeVisible();
  await page.getByRole('button', { name: 'Novo cliente' }).first().click();
  const dialog = page.getByRole('dialog');
  await expect(async () => {
    await dialog.getByLabel('Nome').fill('Maria da Silva');
    await expect(dialog.getByLabel('Nome')).toHaveValue('Maria da Silva', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await dialog.getByLabel('Celular').fill('11987654321');
  await dialog.getByRole('button', { name: 'Salvar' }).click();
  await page.waitForURL(/\/clientes\/[0-9a-f-]{36}$/, { timeout: 30_000 });
  await expect(page.getByRole('heading', { name: 'Maria da Silva' })).toBeVisible();

  await goto(page, '/clientes');
  await expect(async () => {
    await page.getByRole('searchbox').fill('(11) 98765-4321');
    await expect(page.getByText('Maria da Silva')).toBeVisible({ timeout: 3000 });
  }).toPass({ timeout: 30_000 });
});

test('CA-CUS-02 celular repetido pede confirmação antes de cadastrar', async ({ page }) => {
  const first = await page.request.post('/api/bff/api/v1/customers', { data: { id: null, type: 'Individual', name: 'João', phone: '11912345678' } });
  expect(first.status()).toBe(201);

  await goto(page, '/clientes');
  await page.getByRole('button', { name: 'Novo cliente' }).first().click();
  const dialog = page.getByRole('dialog');
  await expect(async () => {
    await dialog.getByLabel('Nome').fill('João Pedro');
    await expect(dialog.getByLabel('Nome')).toHaveValue('João Pedro', { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await dialog.getByLabel('Celular').fill('11912345678');
  await dialog.getByRole('button', { name: 'Salvar' }).click();
  await expect(dialog.getByRole('button', { name: 'Cadastrar mesmo assim' })).toBeVisible();
  await dialog.getByRole('button', { name: 'Cadastrar mesmo assim' }).click();
  await page.waitForURL(/\/clientes\/[0-9a-f-]{36}$/, { timeout: 30_000 });
  await expect(page.getByRole('heading', { name: 'João Pedro' })).toBeVisible();
});

test('F2-FE-11 importa clientes com pré-visualização e relatório por linha', async ({ page }) => {
  await goto(page, '/clientes/importar');
  const csv = 'nome;celular;email\nAna Importada;11933334444;ana@ex.com\nBruno Importado;11944445555;\n;11955556666;\n';
  await expect(async () => {
    await page.getByLabel('Conteúdo do CSV').fill(csv);
    await expect(page.getByLabel('Conteúdo do CSV')).toHaveValue(csv, { timeout: 1000 });
  }).toPass({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Pré-visualizar' }).click();
  await expect(page.getByText(/3 linhas: 2 prontas para importar/)).toBeVisible();
  await expect(page.getByText('Linha 4')).toBeVisible();

  await page.getByRole('button', { name: 'Importar 2 clientes' }).click();
  await expect(page.getByText('2 clientes importados.')).toBeVisible();
  await page.getByRole('button', { name: 'Ver clientes' }).click();
  await expect(page.getByText('Ana Importada')).toBeVisible();
});
