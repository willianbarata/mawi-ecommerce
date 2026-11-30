import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Ordem de serviço — Assistência TecFix (F10).
 * Direita: o balcão abre a OS pelo IMEI e monta o orçamento com duas opções de tela.
 * Esquerda: o cliente recebe o link no celular, escolhe a tela compatível e aprova.
 * Depois: execução com baixa da peça, conclusão, entrega com pagamento — e o acompanhamento do cliente muda.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://tecfix.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.assistencia@orbe.test', password: 'Demo@2026' };

/** Clientes fictícios com iPhone 11 (um por gravação); o IMEI é a busca no balcão. */
const CUSTOMERS = [
  { name: 'Patrícia Lemos', phone: '11982223301', imei: '356789110004401', first: 'Patrícia' },
  { name: 'Marcelo Tavares', phone: '11982223302', imei: '356789110004402', first: 'Marcelo' },
  { name: 'Aline Ferraz', phone: '11982223303', imei: '356789110004403', first: 'Aline' },
  { name: 'Henrique Vasconcelos', phone: '11982223304', imei: '356789110004404', first: 'Henrique' },
];

/** Cena: cria os clientes fictícios (uma vez) e cancela OS em aberto deles de gravações anteriores. */
async function prepareScene() {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  for (const c of CUSTOMERS) {
    const found = await (await api.get(`${API}/customers?q=${c.phone}&pageSize=1`, { headers })).json();
    if (found.items.length > 0) continue;
    const id = await (await api.post(`${API}/customers`, { headers, data: { type: 'Individual', name: c.name, phone: c.phone } })).json();
    await api.post(`${API}/customers/${id}/assets`, { headers, data: { assetType: 'device', name: 'iPhone 11 branco', fields: { kind: 'Celular', make: 'Apple', model: 'iPhone 11', serial: c.imei } } });
  }
  const names = new Set(CUSTOMERS.map((c) => c.name));
  const orders: Array<{ id: string; status: string; customerName: string }> = await (await api.get(`${API}/service-orders`, { headers })).json();
  for (const o of orders.filter((x) => names.has(x.customerName) && !['Delivered', 'Canceled'].includes(x.status))) {
    await api.post(`${API}/service-orders/${o.id}/cancel`, { headers, data: { reason: 'Gravação anterior' } });
  }
  await api.dispose();
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/ordem-servico/${name}.png` });
}

test('ordem-servico', async ({ browser }) => {
  await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const customer = CUSTOMERS[Math.floor(Date.now() / 1000) % CUSTOMERS.length];
  const d = new Director('ordem-servico');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'assistencia', { width: 1440, height: 810, storageState });

  await phone.goto(`${STORE}/contato`);
  await panel.goto(`${PANEL}/ordens-servico`);
  await expect(panel.getByRole('button', { name: 'Nova OS' })).toBeVisible({ timeout: 60_000 });
  await phone.waitForLoadState('networkidle');

  d.say(`${customer.first} chega ao balcão com o iPhone de tela quebrada`);
  const consentStart = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consentStart.isVisible()) await consentStart.click();
  await d.pause(1500);
  await d.click(panel, panel.getByRole('button', { name: 'Nova OS' }), 1000);
  const dialog = panel.getByRole('dialog');

  d.say('O atendente acha o cliente pelo IMEI do aparelho');
  await d.type(panel, dialog.getByLabel(/Buscar .* por nome, telefone, placa ou IMEI/), customer.imei.slice(-6), 90);
  await d.click(panel, panel.getByRole('option', { name: new RegExp(customer.name) }), 1000);
  await d.click(panel, dialog.getByLabel(/^(Veículo|Equipamento|Item do cliente|Aparelho)$/), 600);
  await d.click(panel, panel.getByRole('option', { name: /iPhone 11/ }), 800);
  await d.type(panel, dialog.getByLabel(/^Relato do/), 'Caiu no chão: tela trincada e o touch não responde.', 30);
  await snap(panel, '01-nova-os');
  await d.click(panel, dialog.getByRole('button', { name: 'Abrir OS' }), 500);
  await panel.waitForURL(/\/ordens-servico\/[0-9a-f-]{36}$/, { timeout: 60_000 });
  await d.pause(1500);
  await snap(panel, '02-detalhe');
  const osId = panel.url().split('/').pop()!;
  const os = async () => (await (await panel.request.get(`${PANEL}/api/bff/api/v1/service-orders/${osId}`)).json()) as { trackingToken: string; quoteToken: string | null; number: number };

  d.say('O cliente recebe o link de acompanhamento no WhatsApp');
  await phone.goto(`${STORE}/os/${(await os()).trackingToken}`);
  await phone.waitForLoadState('networkidle');
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await d.click(phone, consent, 600);
  await d.pause(2500);
  await snap(phone, '03-acompanhamento');

  d.say('O técnico diagnostica e monta o orçamento');
  await d.click(panel, panel.getByRole('button', { name: 'Iniciar diagnóstico' }), 1200);
  await d.type(panel, panel.getByLabel('Diagnóstico'), 'Display e touch danificados na queda. Placa, bateria e câmeras OK.', 25);
  await d.click(panel, panel.getByRole('button', { name: 'Salvar' }), 1000);

  d.say('Duas opções de tela: original ou compatível — o cliente escolhe');
  const addItem = async (name: string, group: string) => {
    await d.click(panel, panel.getByLabel('Peça ou serviço'), 400);
    await panel.getByLabel('Peça ou serviço').pressSequentially(name.slice(0, 12), { delay: 60 });
    await d.click(panel, panel.getByRole('option', { name: new RegExp(name.replace(/[()]/g, '.')) }).first(), 400);
    const g = panel.getByLabel('Grupo de opção (opcional)');
    await g.fill('');
    if (group) await d.type(panel, g, group, 60);
    await d.click(panel, panel.getByRole('button', { name: 'Adicionar item' }), 1200);
  };
  await addItem('Tela iPhone 11 (original)', 'Tela');
  await addItem('Tela iPhone 11 (compatível)', 'Tela');
  d.say('E a mão de obra da troca');
  await addItem('Mão de obra — troca de tela', '');
  await snap(panel, '04-orcamento');

  d.say('Orçamento enviado: o link chega no WhatsApp do cliente');
  await d.click(panel, panel.getByRole('button', { name: 'Enviar orçamento', exact: true }), 1500);
  await expect(panel.getByText(/Orçamento v1 enviado/).first()).toBeVisible();
  await phone.goto(`${STORE}/orcamento/${(await os()).quoteToken}`);
  await phone.waitForLoadState('networkidle');
  await d.pause(2000);
  await snap(phone, '05-orcamento-cliente');

  d.say(`${customer.first} escolhe a tela compatível: total de R$ 500,00`);
  await d.click(phone, phone.getByRole('radio', { name: /compatível/ }), 1500);
  await d.type(phone, phone.getByLabel('Seu nome'), customer.name, 50);
  await d.click(phone, phone.getByRole('button', { name: 'Enviar minha resposta' }), 800);
  await expect(phone.getByText('Resposta enviada!')).toBeVisible();
  d.say('Aprovado pelo celular — sem ligação, sem papel');
  await d.pause(2500);
  await snap(phone, '06-aprovado');

  d.say('Na assistência, a OS já está aprovada só com o que o cliente escolheu');
  await panel.reload();
  await panel.waitForLoadState('networkidle');
  await expect(panel.getByText('Aprovada').first()).toBeVisible();
  await d.scroll(panel, 350);
  await d.pause(2500);
  await snap(panel, '07-aprovada');

  d.say('Execução: a tela sai do estoque ao ser aplicada');
  await d.click(panel, panel.getByRole('button', { name: 'Iniciar execução' }), 1500);
  await d.click(panel, panel.getByRole('button', { name: 'Aplicar peça' }), 1500);
  await expect(panel.getByText('Aplicada', { exact: true })).toBeVisible();
  await d.click(panel, panel.getByRole('button', { name: 'Concluir', exact: true }), 1500);
  d.say('Pronto! O cliente vê no acompanhamento que pode buscar');
  await phone.goto(`${STORE}/os/${(await os()).trackingToken}`);
  await phone.waitForLoadState('networkidle');
  await d.pause(2500);
  await snap(phone, '08-pronto');

  d.say('Na retirada: recebe no Pix e entrega');
  await d.click(panel, panel.getByRole('button', { name: 'Entregar', exact: true }), 1200);
  await snap(panel, '09-entregar');
  const deliver = panel.getByRole('dialog');
  await expect(deliver.getByText(/A pagar: R\$\s?500,00/)).toBeVisible();
  await d.pause(1200);
  await d.click(panel, deliver.getByRole('button', { name: 'Receber e entregar' }), 1500);
  await expect(deliver).toBeHidden();
  await expect(panel.getByText('Entregue').first()).toBeVisible();
  d.say('Entregue: vira venda no caixa e a garantia de 90 dias começa a contar');
  await panel.mouse.move(900, 300, { steps: 10 });
  await phone.reload();
  await phone.waitForLoadState('networkidle');
  await d.pause(3500);
  await snap(phone, '10-entregue');
  await snap(panel, '11-entregue');
  await d.finish();
});
