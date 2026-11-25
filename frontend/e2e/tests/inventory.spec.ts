import { goto } from './helpers';
import { expect, test, type Page } from '@playwright/test';

const api = '/api/bff/api/v1';

async function createProduct(page: Page, name: string): Promise<string> {
  const r = await page.request.post(`${api}/catalog/items`, { data: { type: 'Product', name, sku: `E${Date.now()}${Math.floor(Math.random() * 1000)}`, price: 10, unit: 'UN', trackStock: true } });
  expect(r.status()).toBe(201);
  return r.json();
}

test.beforeEach(async ({ page }) => {
  const email = `est${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Loja Estoque ${Date.now()}`, profileCode: 'retail', ownerName: 'Dono', email, password: 'Senha123' },
  });
  expect(response.status()).toBe(201);
});

test('lança saldo inicial pela tela e vê no kardex', async ({ page }) => {
  await createProduct(page, 'Filtro de óleo');
  await goto(page, '/estoque');
  await expect(page.getByText('Nenhum saldo lançado')).toBeVisible();
  await page.getByRole('button', { name: 'Lançar', exact: true }).click();
  const dialog = page.getByRole('dialog');
  await expect(async () => {
    await dialog.getByLabel('Item').fill('filtro');
    await page.getByRole('option', { name: /Filtro de óleo/ }).click({ timeout: 3000 });
  }).toPass({ timeout: 30_000 });
  await dialog.getByLabel('Tipo').click();
  await page.getByRole('option', { name: 'Saldo inicial' }).click();
  await dialog.getByLabel('Quantidade').fill('12');
  await dialog.getByLabel('Custo unitário').fill('1500');
  await dialog.getByRole('button', { name: 'Lançar' }).click();
  await expect(dialog).toBeHidden();

  await page.getByText('Filtro de óleo').first().click();
  await page.waitForURL(/\/estoque\/item\//);
  await expect(page.getByText('Saldo inicial')).toBeVisible();
  await expect(page.getByText(/custo médio R\$\s?15,00/)).toBeVisible();
});

test('CA-INV-01 importa XML da NF-e, vincula e lança no estoque', async ({ page }) => {
  await createProduct(page, 'Muçarela');
  await createProduct(page, 'Caixa de pizza');
  const xml = `<?xml version="1.0" encoding="UTF-8"?>
<nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00"><NFe><infNFe Id="NFe35261111222333000181550010000${String(Date.now()).slice(-7)}10000123" versao="4.00">
<ide><serie>1</serie><nNF>77</nNF><dhEmi>2026-11-20T10:00:00-03:00</dhEmi></ide>
<emit><CNPJ>11222333000181</CNPJ><xNome>Distribuidora Exemplo Ltda</xNome></emit>
<det nItem="1"><prod><cProd>A-100</cProd><cEAN>SEM GTIN</cEAN><xProd>MUCARELA FATIADA</xProd><NCM>04061010</NCM><uCom>UN</uCom><qCom>10</qCom><vUnCom>30.00</vUnCom><vProd>300.00</vProd></prod></det>
<det nItem="2"><prod><cProd>B-200</cProd><cEAN>SEM GTIN</cEAN><xProd>CAIXA PIZZA 35CM</xProd><NCM>48191000</NCM><uCom>PCT</uCom><qCom>2</qCom><vUnCom>50.00</vUnCom><vProd>100.00</vProd></prod></det>
<total><ICMSTot><vFrete>0.00</vFrete></ICMSTot></total></infNFe></NFe></nfeProc>`;

  await goto(page, '/estoque/entradas');
  await page.getByLabel('Arquivo XML da NF-e').setInputFiles({ name: 'nota.xml', mimeType: 'text/xml', buffer: Buffer.from(xml) });
  await page.waitForURL(/\/estoque\/entradas\/[0-9a-f-]{36}$/, { timeout: 30_000 });
  await expect(page.getByText('2 itens precisam de vínculo')).toBeVisible();

  const link = async (line: string, search: string, option: RegExp, factor?: string) => {
    const card = page.locator('.MuiCard-root', { hasText: line });
    await expect(async () => {
      await card.getByLabel('Item do catálogo').fill(search);
      await page.getByRole('option', { name: option }).click({ timeout: 3000 });
    }).toPass({ timeout: 30_000 });
    if (factor) await card.getByLabel(/Unidades por/).fill(factor);
    await card.getByRole('button', { name: 'Vincular' }).click();
    await expect(card.getByText('Vinculado', { exact: true })).toBeVisible();
  };
  await link('MUCARELA FATIADA', 'muçarela', /Muçarela/);
  await link('CAIXA PIZZA 35CM', 'caixa', /Caixa de pizza/, '50');

  await page.getByRole('button', { name: 'Lançar no estoque' }).click();
  await expect(page.getByText('Lançada')).toBeVisible();

  await goto(page, '/estoque');
  await expect(page.getByText('Caixa de pizza')).toBeVisible();
  await expect(page.getByText('100 UN', { exact: true }).first()).toBeVisible();
});

test('CA-INV-03 inventário ajusta só depois de aprovar', async ({ page }) => {
  const id = await createProduct(page, 'Parafuso sextavado');
  const r = await page.request.post(`${api}/inventory/movements`, { data: { itemId: id, variantId: null, locationId: null, kind: 'InitialBalance', quantity: 50, unitCost: 0.1 } });
  expect(r.ok()).toBeTruthy();

  await goto(page, '/estoque/inventarios');
  await page.getByRole('button', { name: 'Novo inventário' }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Abrir' }).click();
  await page.waitForURL(/\/estoque\/inventarios\/[0-9a-f-]{36}$/, { timeout: 30_000 });

  await expect(async () => {
    await page.getByLabel('Item (nome ou código de barras)').fill('parafuso');
    await page.getByRole('option', { name: /Parafuso sextavado/ }).click({ timeout: 3000 });
  }).toPass({ timeout: 30_000 });
  await page.getByLabel('Quantidade').fill('45');
  await page.getByRole('button', { name: 'Registrar' }).click();
  await expect(page.getByText('1 item com diferença')).toBeVisible();

  const before = await (await page.request.get(`${api}/inventory/stock?itemId=${id}`)).json();
  expect(before.items[0].onHand).toBe(50);

  await page.getByRole('button', { name: 'Aprovar e ajustar' }).click();
  await expect(page.getByText(/1 ajuste lançado/)).toBeVisible();
  const after = await (await page.request.get(`${api}/inventory/stock?itemId=${id}`)).json();
  expect(after.items[0].onHand).toBe(45);
});
