import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: CRM — Assistência TecFix (F11).
 * Esquerda: uma empresa pede contrato de manutenção pelo formulário do site, no celular.
 * Direita: o contato cai no CRM, vira cliente + negócio no funil, avança no kanban, ganha uma tarefa
 * e, ao ser ganho, gera o orçamento sozinho; a ficha 360 junta tudo.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://tecfix.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.assistencia@orbe.test', password: 'Demo@2026' };

const LEADS = [
  { name: 'Vanessa Rocha', company: 'Rocha & Lima Advogados', phone: '11973330101', email: 'vanessa@rochalima.adv.br', first: 'Vanessa' },
  { name: 'Eduardo Martins', company: 'Martins Contabilidade', phone: '11973330102', email: 'eduardo@martinscontabil.com.br', first: 'Eduardo' },
  { name: 'Simone Araújo', company: 'Clínica Bem Viver', phone: '11973330103', email: 'simone@bemviver.med.br', first: 'Simone' },
  { name: 'Ricardo Nunes', company: 'Nunes Engenharia', phone: '11973330104', email: 'ricardo@nunesengenharia.com.br', first: 'Ricardo' },
];

/** Cena: contatos novos e negócios em aberto dos personagens de gravações anteriores saem do caminho. */
async function prepareScene() {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const names = new Set(LEADS.map((l) => l.name));
  const leads: Array<{ id: string; name: string; status: string }> = await (await api.get(`${API}/crm/leads?status=New`, { headers })).json();
  for (const l of leads.filter((x) => names.has(x.name))) await api.post(`${API}/crm/leads/${l.id}/discard`, { headers, data: {} });
  const deals: Array<{ id: string; customerName: string | null; status: string }> = await (await api.get(`${API}/crm/deals`, { headers })).json();
  for (const deal of deals.filter((x) => x.customerName && names.has(x.customerName) && x.status === 'Open')) {
    await api.post(`${API}/crm/deals/${deal.id}/lose`, { headers, data: { reason: 'Gravação anterior' } });
  }
  await api.dispose();
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/crm/${name}.png` });
}

test('crm', async ({ browser }) => {
  await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  // Celular novo a cada gravação: o contato vira um cliente novo (a ficha 360 não herda gravações anteriores).
  const base = LEADS[Math.floor(Date.now() / 1000) % LEADS.length];
  const lead = { ...base, phone: `119${String(Date.now()).slice(-8)}` };
  const d = new Director('crm');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'crm', { width: 1440, height: 810, storageState });

  await phone.goto(`${STORE}/contato?utm_source=google&utm_campaign=manutencao-empresas`);
  await panel.goto(`${PANEL}/crm?aba=contatos`);
  await expect(panel.getByRole('button', { name: 'Novo contato' })).toBeVisible({ timeout: 60_000 });
  await phone.waitForLoadState('networkidle');
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await consent.click();

  d.say(`${lead.first}, da ${lead.company}, chega pelo anúncio do Google`);
  await d.pause(1500);
  await d.type(phone, phone.getByLabel('Seu nome'), lead.name, 45);
  await d.type(phone, phone.getByLabel('Celular com DDD'), lead.phone, 45);
  await d.type(phone, phone.getByLabel('Como podemos ajudar?'), `Somos a ${lead.company}: queremos contrato de manutenção para 8 notebooks.`, 18);
  await snap(phone, '01-form');
  await d.click(phone, phone.getByRole('button', { name: 'Enviar' }), 1500);
  await snap(phone, '02-enviado');

  d.say('No CRM, o contato cai em "Contatos" com a origem e a campanha');
  await panel.reload();
  await panel.waitForLoadState('networkidle');
  const card = panel.locator('.MuiPaper-root').filter({ hasText: lead.name }).first();
  await expect(card).toBeVisible();
  await panel.mouse.move(700, 350, { steps: 10 });
  await d.pause(2500);
  await snap(panel, '03-contatos');

  d.say('Um clique: vira cliente e negócio no funil');
  await d.click(panel, card.getByRole('button', { name: 'Converter' }), 1500);
  await d.click(panel, panel.getByRole('tab', { name: 'Funil' }), 1500);
  await snap(panel, '04-funil');

  d.say('O vendedor qualifica: limpeza preventiva de 8 notebooks');
  const deal = panel.getByText(`Contato — ${lead.name}`).first();
  await d.click(panel, deal, 1500);
  await snap(panel, '05-deal');
  await d.click(panel, panel.getByRole('dialog').getByRole('button', { name: 'Abrir' }), 1200);
  const edit = panel.getByRole('dialog');
  const title = edit.getByLabel('Título do negócio');
  await title.fill('');
  await d.type(panel, title, 'Contrato anual — manutenção de 8 notebooks', 30);
  await d.click(panel, edit.getByLabel('Item'), 400);
  await edit.getByLabel('Item').pressSequentially('Limpeza', { delay: 70 });
  await d.click(panel, panel.getByRole('option', { name: /Limpeza interna/ }).first(), 600);
  await d.click(panel, edit.getByRole('button', { name: 'Adicionar', exact: true }), 800);
  const qty = edit.getByLabel('Qtd.');
  await d.click(panel, qty, 200);
  await qty.selectText();
  await qty.pressSequentially('8', { delay: 120 });
  await d.pause(600);
  await snap(panel, '06-editar');
  await d.click(panel, edit.getByRole('button', { name: 'Salvar' }), 1500);
  const close = panel.getByRole('dialog').getByRole('button', { name: /fechar|close/i }).first();
  if (await close.isVisible()) await d.click(panel, close, 800);

  d.say('Proposta enviada: arrasta o negócio no funil');
  const card2 = panel.getByText('Contrato anual — manutenção de 8 notebooks').first();
  const column = panel.getByText('Proposta enviada', { exact: true }).first();
  await d.drag(panel, card2, column);
  await snap(panel, '07-arrastado');

  d.say('Cliente aceitou: ganhar o negócio já gera o orçamento');
  await d.click(panel, panel.getByText('Contrato anual — manutenção de 8 notebooks').first(), 1200);
  const detail = panel.getByRole('dialog');
  await d.click(panel, detail.getByLabel('Ao ganhar'), 600);
  await d.click(panel, panel.getByRole('option', { name: 'Gerar orçamento' }), 800);
  await d.click(panel, detail.getByRole('button', { name: 'Ganhar' }), 1500);
  await snap(panel, '08-ganho');
  await d.pause(1500);

  d.say(`Ficha 360: o negócio ganho já está na linha do tempo do cliente`);
  const deals: Array<{ title: string; customerId: string; status: string }> = await (await panel.request.get(`${PANEL}/api/bff/api/v1/crm/deals`)).json();
  const won = deals.find((x) => x.title === 'Contrato anual — manutenção de 8 notebooks' && x.status === 'Won');
  await panel.goto(`${PANEL}/clientes/${won!.customerId}`);
  await panel.waitForLoadState('networkidle');
  await d.click(panel, panel.getByRole('tab', { name: 'Relacionamento' }), 500);
  await expect(panel.getByText('Linha do tempo')).toBeVisible({ timeout: 60_000 });
  await panel.mouse.move(900, 400, { steps: 10 });
  await d.pause(3500);
  await snap(panel, '09-360');
  await d.finish();
});
