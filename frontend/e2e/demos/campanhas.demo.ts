import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: CRM — campanhas e fidelidade, Moda Urbana Store (F11).
 * Direita: segmento com quem autorizou WhatsApp (contagem na hora) → campanha com cupom → envio que respeita
 * o consentimento e mostra quem ficou de fora e por quê.
 * Esquerda: a cliente abre o link de fidelidade e vê o cashback de 5% da última compra.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://modaurbana.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.modaurbana@mawi.test', password: 'Demo@2026' };
const CUSTOMER = 'Larissa Moura';
const CAMPAIGN = 'Semana do básico — 15% off';

/** Cena: uma compra paga da Larissa (gera o cashback) e o token do link de saldo dela. */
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
  const customer = (await get(`/customers?q=${encodeURIComponent(CUSTOMER)}&pageSize=1`)).items[0];
  const items: Array<{ id: string; name: string }> = (await get('/catalog/items?pageSize=100')).items;
  const id = (name: string) => items.find((i) => i.name === name)!.id;
  const order = await post('/sales/orders', {
    channel: 'Pos', serviceType: 'Counter', customerId: customer.id, place: true,
    lines: [{ itemId: id('Mochila Urbana 20L'), quantity: 1 }, { itemId: id('Boné Aba Curva'), quantity: 1 }],
  });
  await post(`/sales/orders/${order.id}/payments`, { method: 'Pix', amount: order.total });
  // O cashback entra pelo evento de pedido pago (assíncrono): espera aparecer no extrato.
  let ledger = await get(`/crm/loyalty/${customer.id}/ledger`);
  for (let i = 0; i < 30 && !ledger.entries.some((e: { orderId: string }) => e.orderId === order.id); i++) {
    await new Promise((r) => setTimeout(r, 1000));
    ledger = await get(`/crm/loyalty/${customer.id}/ledger`);
  }
  // Gravações repetidas no mesmo dia esbarram no limite de frequência (1 mensagem a cada N dias): desliga só
  // durante a gravação; restoreSettings() devolve o valor no fim.
  const settings = await get('/crm/settings');
  savedSettings = settings;
  const r = await api.put(`${API}/crm/settings`, { headers, data: { ...settings, marketingIntervalDays: 0, quietStartHour: 0, quietEndHour: 0 } });
  if (!r.ok()) throw new Error(`settings: ${r.status()} ${await r.text()}`);
  // Rascunhos desta demonstração deixados por gravações interrompidas saem da lista.
  for (const c of await get('/crm/campaigns') as Array<{ id: string; name: string; status: string }>) {
    if (c.name === CAMPAIGN && c.status === 'Draft') await api.post(`${API}/crm/campaigns/${c.id}/cancel`, { headers, data: {} });
  }
  await api.dispose();
  return ledger.token as string;
}

let savedSettings: Record<string, unknown> | null = null;

async function restoreSettings() {
  if (!savedSettings) return;
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  await api.put(`${API}/crm/settings`, { headers: { Authorization: `Bearer ${session.accessToken}` }, data: savedSettings });
  await api.dispose();
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/campanhas/${name}.png` });
}

test.afterAll(restoreSettings);

test('campanhas', async ({ browser }) => {
  const token = await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const d = new Director('campanhas');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'crm', { width: 1440, height: 810, storageState });

  await phone.goto(`${STORE}/fidelidade/${token}`);
  await panel.goto(`${PANEL}/crm?aba=segmentos`);
  await expect(panel.getByRole('button', { name: 'Novo segmento' })).toBeVisible({ timeout: 60_000 });
  await phone.waitForLoadState('networkidle');
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await consent.click();

  d.say(`${CUSTOMER} comprou e ganhou 5% de cashback — o saldo fica no link dela`);
  await d.pause(3000);
  await snap(phone, '01-fidelidade');

  d.say('Na loja: segmento de quem comprou nos últimos 30 dias — a contagem sai na hora');
  await d.click(panel, panel.getByRole('button', { name: 'Novo segmento' }), 1000);
  const dialog = panel.getByRole('dialog');
  const segmentName = `Compraram nos últimos 30 dias · ${new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}`;
  await d.type(panel, dialog.getByLabel('Nome do segmento'), segmentName, 30);
  const days = dialog.getByLabel('Comprou nos últimos (dias)');
  await d.click(panel, days, 300);
  await days.fill('30');
  await d.pause(600);
  await d.pause(2000);
  await snap(panel, '02-segmento');
  await d.click(panel, dialog.getByRole('button', { name: 'Salvar' }), 1200);

  d.say('Campanha em 5 passos: público, mensagem, oferta, quando e revisão');
  await d.click(panel, panel.getByRole('tab', { name: 'Campanhas' }), 1200);
  await d.click(panel, panel.getByRole('button', { name: 'Nova campanha' }), 1000);
  const wizard = panel.getByRole('dialog');
  await d.type(panel, wizard.getByLabel('Nome da campanha'), CAMPAIGN, 35);
  await d.click(panel, wizard.getByLabel('Segmento'), 600);
  await d.click(panel, panel.getByRole('option', { name: segmentName }), 800);
  await d.click(panel, wizard.getByRole('button', { name: 'Avançar' }), 800);
  await wizard.getByLabel('Mensagem').fill('');
  await d.type(panel, wizard.getByLabel('Mensagem'), 'Oi {nome}! Semana do básico na Moda Urbana: use o cupom {cupom} e leve 15% off em camisetas e moletons.', 18);
  await d.click(panel, wizard.getByRole('button', { name: 'Avançar' }), 800);
  await d.type(panel, wizard.getByLabel('Cupom (opcional)'), 'basico15', 80);
  await d.click(panel, wizard.getByRole('button', { name: 'Avançar' }), 800);
  await d.click(panel, wizard.getByRole('button', { name: 'Avançar' }), 1200);
  d.say('Revisão: a mensagem já sai com o nome e o cupom de cada cliente');
  await d.pause(2500);
  await snap(panel, '03-revisao');
  await d.click(panel, wizard.getByRole('button', { name: 'Confirmar' }), 1500);
  await expect(wizard).toBeHidden();
  d.say('Enviada pelo WhatsApp — quem não autorizou ficou de fora, com o motivo');
  const row = panel.locator('.MuiPaper-root').filter({ hasText: CAMPAIGN }).filter({ hasText: 'Enviada' }).first(); // a mais nova vem primeiro
  await expect(panel.getByText(/enviadas · \d+ excluídas/).first()).toBeVisible({ timeout: 20_000 });
  await d.pause(1500);
  await snap(panel, '04-enviada');
  await d.click(panel, row, 2000);
  await snap(panel, '05-metricas');
  await d.pause(3000);

  d.say('O saldo de cashback da Larissa continua no link — e entra como crédito no caixa');
  await phone.reload();
  await phone.waitForLoadState('networkidle');
  await phone.mouse.move(200, 330, { steps: 10 });
  await d.pause(3500);
  await d.finish();
});
