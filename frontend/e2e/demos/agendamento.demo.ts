import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Agendamento online — Barbearia Navalha de Ouro (F9).
 * Esquerda: o cliente agenda pelo celular (serviço → barbeiro → dia → horário) e confirma presença.
 * Direita: a recepção vê o horário na agenda, registra a chegada, o atendimento e o pagamento;
 * a comissão do barbeiro é lançada sozinha.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://navalha.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.barbearia@mawi.test', password: 'Demo@2026' };

/** Clientes fictícios (um por gravação). */
const CUSTOMERS = [
  { name: 'Rafael Monteiro', phone: '11981234567' },
  { name: 'Gustavo Pereira', phone: '11972345678' },
  { name: 'Thiago Nogueira', phone: '11963456789' },
  { name: 'Felipe Andrade', phone: '11954567890' },
  { name: 'Leonardo Batista', phone: '11945678901' },
];

/** Cena limpa: agendamentos em aberto dos clientes fictícios de gravações anteriores são cancelados (liberam os horários). */
async function prepareScene() {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const from = new Date(Date.now() - 86_400_000).toISOString();
  const to = new Date(Date.now() + 7 * 86_400_000).toISOString();
  const cal = await (await api.get(`${API}/scheduling/calendar?from=${from}&to=${to}`, { headers })).json();
  const names = new Set(CUSTOMERS.map((c) => c.name));
  const open = ['PendingDeposit', 'Scheduled', 'Confirmed', 'CheckedIn', 'InService'];
  const list = (Array.isArray(cal) ? cal : cal.appointments) as Array<{ id: string; customerName: string; status: string }>;
  for (const a of list) {
    if (names.has(a.customerName) && open.includes(a.status)) {
      await api.post(`${API}/scheduling/appointments/${a.id}/status`, { headers, data: { action: 'cancel', reason: 'Gravação anterior' } });
    }
  }
  await api.dispose();
}

const chipOf = (d: Date) => `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}`;
const isoOf = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/agendamento/${name}.png` });
}

test('agendamento', async ({ browser }) => {
  await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const customer = CUSTOMERS[Math.floor(Date.now() / 1000) % CUSTOMERS.length];
  const d = new Director('agendamento');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'barbearia', { width: 1440, height: 810, storageState });

  await panel.goto(`${PANEL}/agenda?aba=dia`);
  await phone.goto(`${STORE}/agendar`);
  await phone.waitForLoadState('networkidle');
  await expect(panel.getByRole('button', { name: 'Novo agendamento' })).toBeVisible({ timeout: 60_000 });

  d.say('Cliente abre o agendamento online da Navalha de Ouro');
  await d.pause(1500);
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await d.click(phone, consent, 800);
  await snap(phone, '01-servicos');

  d.say('Escolhe o serviço: Corte masculino (30 min)');
  await d.click(phone, phone.getByText('Corte masculino', { exact: true }), 1200);
  await snap(phone, '02-profissional');

  d.say('Prefere o Bruno, barbeiro sênior');
  await d.click(phone, phone.getByRole('button', { name: 'Bruno (sênior)' }), 1200);

  // Hoje, se ainda houver horário; senão amanhã.
  d.say('Escolhe o dia: só aparecem horários realmente livres');
  let day = new Date();
  await d.click(phone, phone.getByRole('button', { name: chipOf(day), exact: true }), 1500);
  if (await phone.getByText('Sem horários neste dia').isVisible()) {
    day = new Date(Date.now() + 86_400_000);
    await d.click(phone, phone.getByRole('button', { name: chipOf(day), exact: true }), 1500);
  }
  await snap(phone, '03-horarios');
  const slot = phone.getByRole('button', { name: /^\d{2}:\d{2}$/ }).first();
  const time = (await slot.textContent())!.trim();
  d.say(`Horário das ${time} com o Bruno`);
  await d.click(phone, slot, 1200);

  d.say('Só nome e celular — sem cadastro, sem senha');
  await d.type(phone, phone.getByLabel('Seu nome'), customer.name, 50);
  await d.type(phone, phone.getByLabel('Celular com DDD'), customer.phone, 50);
  await snap(phone, '04-dados');
  await d.click(phone, phone.getByRole('button', { name: 'Confirmar agendamento' }), 500);
  await phone.waitForURL(/\/reserva\//, { timeout: 30_000 });
  await d.pause(1500);
  d.say('Agendado! A reserva fica no celular do cliente');
  await snap(phone, '05-reserva');
  await d.pause(2000);

  // Painel: agenda do dia do agendamento.
  if (isoOf(day) !== isoOf(new Date())) await panel.getByLabel('Data').first().fill(isoOf(day));
  const card = panel.getByText(`${time} · ${customer.name}`).first();
  await expect(card).toBeVisible({ timeout: 30_000 });
  d.say(`Na barbearia, o horário das ${time} já aparece na agenda do Bruno`);
  await card.scrollIntoViewIfNeeded();
  await panel.mouse.move(700, 400, { steps: 10 });
  await d.pause(3000);
  await snap(panel, '06-agenda');

  d.say('Na véspera ou no dia, o cliente confirma presença pelo link');
  await d.click(phone, phone.getByRole('button', { name: 'Confirmar presença' }), 1500);
  await expect(phone.getByText('Confirmado').first()).toBeVisible();
  await d.pause(1500);

  d.say('A recepção abre o atendimento: já aparece confirmado');
  await panel.reload();
  await panel.waitForLoadState('networkidle');
  const card2 = panel.getByText(`${time} · ${customer.name}`).first();
  const dialog = panel.getByRole('dialog');
  await card2.scrollIntoViewIfNeeded();
  await d.click(panel, card2, 1500);
  await expect(dialog.getByText('Confirmado').first()).toBeVisible();
  await snap(panel, '07-dialog');

  d.say('Cliente chegou: a recepção marca a chegada');
  await d.click(panel, dialog.getByRole('button', { name: 'Chegou', exact: true }), 1200);
  await expect(dialog).toBeHidden();

  d.say('O Bruno inicia o atendimento');
  await d.click(panel, card2, 1000);
  await d.click(panel, dialog.getByRole('button', { name: 'Iniciar', exact: true }), 1200);
  await expect(dialog).toBeHidden();

  d.say('Fim do corte: recebe no Pix e conclui — vira venda no caixa');
  await d.click(panel, card2, 1200);
  await snap(panel, '08-concluir');
  await d.click(panel, dialog.getByRole('button', { name: /^Concluir/ }), 1500);
  await expect(dialog).toBeHidden();

  d.say('No celular, a reserva aparece como concluída');
  await phone.reload();
  await expect(phone.getByText('Concluído').first()).toBeVisible();
  await d.pause(2500);
  await snap(phone, '09-concluido');

  d.say('A comissão do Bruno (40% = R$ 20,00) é lançada sozinha');
  await d.click(panel, panel.getByRole('tab', { name: 'Comissões' }), 2000);
  await panel.mouse.move(800, 450, { steps: 10 });
  await d.pause(3500);
  await snap(panel, '10-comissoes');
  await d.finish();
});
