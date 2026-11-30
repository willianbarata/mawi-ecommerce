import { expect, test } from '@playwright/test';
import { goto } from './helpers';

/** F1-FE-10: busca universal (Ctrl+K) e seletor de unidade ativa enviado como X-Establishment-Id. */
const api = (path: string) => `/api/bff/api/v1${path}`;

test('Ctrl+K acha o cliente e o seletor de unidade manda a unidade escolhida', async ({ page }) => {
  test.setTimeout(90_000);
  const stamp = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  expect(
    (await page.request.post('/api/auth/signup', {
      data: { businessName: `Loja Busca ${stamp}`, profileCode: 'retail', ownerName: 'Dono', email: `busca${stamp}@teste.com.br`, password: 'Senha123' },
    })).status(),
  ).toBe(201);
  const customer = await page.request.post(api('/customers'), { data: { type: 'Individual', name: 'Josefina Palheta', phone: '11977770001', allowDuplicate: true } });
  expect(customer.ok(), await customer.text()).toBeTruthy();
  const address = { zipCode: '01001000', street: 'Praça da Sé', number: '10', complement: null, district: 'Sé', city: 'São Paulo', state: 'SP', cityIbgeCode: '3550308' };
  for (const name of ['Matriz Paulista', 'Filial Centro']) {
    const unit = await page.request.post(api('/org/establishments'), {
      data: { name, document: null, stateRegistration: null, municipalRegistration: null, taxRegime: null, address, phone: null, email: null },
    });
    expect(unit.ok(), await unit.text()).toBeTruthy();
  }

  await goto(page, '/inicio');
  await page.keyboard.press('Control+k');
  const search = page.getByRole('combobox', { name: /Buscar telas/ });
  await search.fill('palheta');
  await expect(page.getByRole('option', { name: /Josefina Palheta/ })).toBeVisible({ timeout: 15_000 });
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/clientes\/[0-9a-f-]{36}$/);

  // Ações e telas sem digitar nada no servidor.
  await page.keyboard.press('Control+k');
  await page.getByRole('combobox', { name: /Buscar telas/ }).fill('nova venda');
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/vendas\/novo$/);

  // Duas unidades → o seletor aparece; a escolha recarrega a tela e vai no cabeçalho das chamadas.
  await page.getByRole('button', { name: 'Unidade' }).click();
  await page.getByRole('menuitem', { name: /Filial Centro/ }).click();
  await expect(page.getByRole('button', { name: 'Unidade' })).toContainText('Filial Centro', { timeout: 15_000 });
  await page.keyboard.press('Control+k');
  const sent = page.waitForRequest((r) => r.url().includes('/api/bff/api/v1/customers?q=josefa'));
  await page.getByRole('combobox', { name: /Buscar telas/ }).fill('josefa');
  expect((await sent).headers()['x-establishment-id']).toMatch(/^[0-9a-f-]{36}$/);
});
