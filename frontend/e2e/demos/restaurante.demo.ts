import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Restaurante — salão, cozinha e conta (F8), Pizzaria Bella Napoli.
 * Esquerda: o cliente lê o QR da mesa 5, pede pelo celular e depois pede a conta.
 * Direita: o garçom aprova no mapa de mesas, a cozinha (KDS) prepara e a conta é dividida e fechada.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://bellanapoli.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.pizzaria@orbe.test', password: 'Demo@2026' };
const TABLE = '5';

/**
 * Cena: contas abertas antigas são canceladas; a mesa 3 (2 pessoas) e a 7 (4 pessoas, conta pedida) recebem contas
 * novas com bebidas e porção, como num salão em movimento; a mesa 5 fica livre. Devolve o token do QR da mesa 5.
 */
async function prepareScene(): Promise<string> {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const get = async (path: string) => (await api.get(`${API}${path}`, { headers })).json();
  const post = async (path: string, data: object) => {
    const r = await api.post(`${API}${path}`, { headers, data });
    if (!r.ok()) throw new Error(`${path}: ${r.status()} ${await r.text()}`);
    return r.json();
  };
  const tables: Array<{ id: string; number: string; qrToken: string; tabId: string | null }> = await get('/foodservice/tables');
  // Contas antigas: sem itens, cancela; com itens enviados, recebe o saldo no Pix e fecha (como no fim de um atendimento).
  for (const t of tables.filter((x) => x.tabId)) {
    const canceled = await api.post(`${API}/foodservice/tabs/${t.tabId}/cancel`, { headers, data: { reason: 'Cena da demonstração' } });
    if (canceled.ok()) continue;
    const tab = await get(`/foodservice/tabs/${t.tabId}`);
    if (tab.bill.balance > 0) await post(`/foodservice/tabs/${t.tabId}/payments`, { method: 'Pix', amount: tab.bill.balance, received: null, reference: null });
    await post(`/foodservice/tabs/${t.tabId}/close`, {});
  }
  for (const t of tables) await api.post(`${API}/foodservice/tables/${t.id}/attend`, { headers, data: {} });
  const items: Array<{ id: string; name: string }> = (await get('/catalog/items?pageSize=100')).items;
  const id = (name: string) => items.find((i) => i.name === name)!.id;
  const line = (name: string, quantity: number) => ({ clientId: crypto.randomUUID(), itemId: id(name), variantId: null, quantity, notes: null, modifiers: [] });
  const open = async (number: string, people: number, lines: object[]) => {
    const table = tables.find((t) => t.number === number)!;
    const tab = await post('/foodservice/tabs', { tableId: table.id, label: null, people, customerName: null });
    await post(`/foodservice/tabs/${tab.id}/items`, { items: lines, send: true });
    return tab.id as string;
  };
  await open('3', 2, [line('Cerveja Heineken long neck', 2), line('Batata frita com cheddar e bacon', 1)]);
  const seven = await open('7', 4, [line('Coca-Cola 2L', 1), line('Frango a passarinho', 1)]);
  await post(`/foodservice/tabs/${seven}/request-bill`, {});
  // Os pedidos dessas mesas já saíram da cozinha.
  for (const t of await get('/foodservice/kds/tickets') as Array<{ id: string }>) {
    for (const status of ['Preparing', 'Ready', 'Done']) await api.post(`${API}/foodservice/kds/tickets/${t.id}/status`, { headers, data: { status } });
  }
  await api.dispose();
  return tables.find((t) => t.number === TABLE)!.qrToken;
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/restaurante/${name}.png` });
}

test('restaurante', async ({ browser }) => {
  const qr = await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const d = new Director('restaurante');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'salao', { width: 1440, height: 810, storageState });

  await phone.goto(`${STORE}/mesa/${qr}`);
  await panel.goto(`${PANEL}/salao`);
  await phone.waitForLoadState('networkidle');
  await panel.waitForLoadState('networkidle');
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await consent.click();

  d.say('Na mesa 5, o cliente lê o QR Code com o celular');
  await d.pause(2500);
  await snap(phone, '01-mesa');
  await snap(panel, '02-salao');

  d.say('Pede uma Margherita de massa tradicional…');
  await d.click(phone, phone.getByText('Pizza Margherita', { exact: true }).first(), 1200);
  await d.click(phone, phone.getByRole('radio', { name: /Tradicional/ }), 800);
  await snap(phone, '03-pizza');
  await d.click(phone, phone.getByRole('button', { name: /^Adicionar/ }).last(), 1200);
  d.say('…e duas Cocas em lata');
  await d.scroll(phone, 900);
  await d.click(phone, phone.getByText('Coca-Cola lata 350ml', { exact: true }).first(), 1000);
  await d.click(phone, phone.getByRole('button', { name: /Mais um|Aumentar/ }).first(), 600);
  await d.click(phone, phone.getByRole('button', { name: /^Adicionar/ }).last(), 1200);
  await snap(phone, '04-carrinho');
  d.say('Envia: o garçom confirma antes de ir para a cozinha');
  await d.click(phone, phone.getByRole('button', { name: /^Enviar pedido/ }), 1500);
  await snap(phone, '05-enviado');

  d.say('No mapa de mesas, a mesa 5 avisa que tem pedido pelo QR');
  await d.pause(4000);
  await snap(panel, '06-salao-qr');

  d.say('O garçom abre a mesa 5 e aprova o pedido');
  await d.click(panel, panel.getByRole('button', { name: /^5 · / }), 1500);
  await snap(panel, '07-mesa5');
  await d.click(panel, panel.getByRole('button', { name: 'Aprovar pedidos do QR' }), 1500);
  await snap(panel, '08-aprovado');

  d.say('Na cozinha, a pizza aparece no forno e a bebida no bar');
  await d.click(panel, panel.getByRole('button', { name: 'Cozinha (KDS)' }), 2500);
  await snap(panel, '09-kds');
  const pizza = panel.locator('.MuiCard-root').filter({ hasText: 'Pizza Margherita' }).filter({ hasText: 'Mesa 5' });
  const drinks = panel.locator('.MuiCard-root').filter({ hasText: 'Coca-Cola lata' }).filter({ hasText: 'Mesa 5' });
  await expect(pizza).toBeVisible();
  d.say('O pizzaiolo inicia… e marca pronto quando sai do forno');
  await d.click(panel, pizza.getByRole('button', { name: /Iniciar/i }), 1500);
  await d.click(panel, drinks.getByRole('button', { name: /Iniciar/i }), 1000);
  await d.click(panel, drinks.getByRole('button', { name: /Pronto/i }), 1200);
  await d.click(panel, pizza.getByRole('button', { name: /Pronto/i }), 1500);
  await snap(panel, '10-pronto');
  d.say('Expedição: o garçom leva à mesa e marca entregue');
  await d.click(panel, pizza.getByRole('button', { name: /Entregue/i }), 1000);
  await d.click(panel, drinks.getByRole('button', { name: /Entregue/i }), 1500);
  await snap(panel, '11-entregue');

  d.say('Fim da refeição: o cliente pede a conta pelo celular');
  await phone.evaluate(() => window.scrollTo({ top: 0, behavior: 'smooth' }));
  await d.pause(800);
  await d.click(phone, phone.getByRole('button', { name: 'Pedir a conta' }), 1500);
  await snap(phone, '12-conta-pedida');
  await d.click(panel, panel.getByRole('button', { name: 'Salão' }), 2500);
  d.say('No salão, a mesa 5 fica laranja: conta pedida');
  await expect(panel.getByRole('button', { name: /^5 · Conta pedida/ })).toBeVisible({ timeout: 20_000 });
  await d.pause(2000);
  await snap(panel, '13-salao-conta');
  await d.click(panel, panel.getByRole('button', { name: /^5 · / }), 1200);
  await d.click(panel, panel.getByRole('button', { name: 'Conta', exact: true }), 1500);
  await snap(panel, '14-conta');
  const bill = panel.getByRole('dialog');
  d.say('Conta com 10% de serviço, dividida em 2');
  await d.click(panel, bill.getByLabel('Dividir em').or(bill.getByRole('combobox')).first(), 600);
  await d.click(panel, panel.getByRole('option', { name: '2', exact: true }), 1200);
  d.say('Uma parte no Pix, a outra no cartão de débito');
  await d.click(panel, bill.getByRole('button', { name: 'Pix', exact: true }), 500);
  await d.click(panel, bill.getByRole('button', { name: /^Receber/ }), 1500);
  await d.click(panel, bill.getByRole('button', { name: 'Débito', exact: true }), 500);
  await d.click(panel, bill.getByRole('button', { name: /^Receber/ }), 1500);
  await snap(panel, '15-pago');
  d.say('Conta fechada: vira venda no caixa e a mesa volta a ficar livre');
  await d.click(panel, bill.getByRole('button', { name: 'Fechar a conta' }), 2000);
  await snap(panel, '16-fechada');
  await d.click(panel, panel.getByRole('button', { name: 'Salão' }), 500);
  await expect(panel.getByRole('button', { name: /^5 · Livre/ })).toBeVisible({ timeout: 20_000 });
  await panel.mouse.move(950, 300, { steps: 10 });
  await d.pause(3500);
  await snap(panel, '17-livre');
  await d.finish();
});
