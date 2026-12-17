import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Cardápio digital e delivery — Pizzaria Bella Napoli (F5).
 * Esquerda: a cliente no celular faz o pedido pelo cardápio. Direita: a pizzaria recebe no painel,
 * aceita, prepara, chama o entregador e conclui; o acompanhamento da cliente muda sozinho.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://bellanapoli.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.pizzaria@mawi.test', password: 'Demo@2026' };

/**
 * Cena limpa: o quadro começa vazio para o pedido da cliente ser o foco. Pedidos abertos de antes
 * seguem o fluxo normal até "Entregue" (ficam em Concluídos como um dia de trabalho); Pix não pago é cancelado.
 */
async function prepareScene() {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const couriers: Array<{ id: string }> = await (await api.get(`${API}/foodservice/couriers`, { headers })).json();
  const act = (id: string, action: string, data?: object) => api.post(`${API}/foodservice/orders/${id}/${action}`, { headers, data: data ?? {} });
  for (const scope of ['active', 'day']) {
    const orders: Array<{ id: string; status: string; type: string; courierId: string | null }> = await (await api.get(`${API}/foodservice/orders?scope=${scope}`, { headers })).json();
    for (const o of orders) {
      if (o.status === 'AwaitingPayment') await act(o.id, 'cancel', { reason: 'Pix não pago' });
      if (o.status === 'New') await act(o.id, 'accept');
      if (['New', 'Preparing'].includes(o.status)) await act(o.id, 'ready');
      if (['New', 'Preparing', 'Ready'].includes(o.status) && o.type === 'Delivery') {
        if (!o.courierId && couriers[0]) await act(o.id, 'assign-courier', { courierId: couriers[0].id });
        await act(o.id, 'dispatch');
      }
      if (['New', 'Preparing', 'Ready', 'OutForDelivery'].includes(o.status)) await act(o.id, 'complete');
    }
  }
  await api.dispose();
}

/** Clientes fictícias (uma por gravação) com endereço na área da Bela Vista. */
const CUSTOMERS = [
  { name: 'Juliana Ribeiro', phone: '11987654321', street: 'Avenida Paulista', number: '1578' },
  { name: 'Camila Duarte', phone: '11976543210', street: 'Rua Treze de Maio', number: '842' },
  { name: 'Renata Albuquerque', phone: '11965432109', street: 'Rua Frei Caneca', number: '310' },
  { name: 'Beatriz Moura', phone: '11954321098', street: 'Alameda Santos', number: '1200' },
  { name: 'Larissa Campos', phone: '11943210987', street: 'Rua Itapeva', number: '95' },
];

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/cardapio/${name}.png` });
}

test('cardapio', async ({ browser }) => {
  await prepareScene();

  // Login do painel fora da gravação: o vídeo já começa no painel de pedidos.
  const login = await browser.newContext();
  const lp = await login.newPage();
  const res = await lp.request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const customer = CUSTOMERS[Math.floor(Date.now() / 1000) % CUSTOMERS.length];
  const d = new Director('cardapio');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, hasTouch: false, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'pizzaria', { width: 1440, height: 810, storageState });

  await panel.goto(`${PANEL}/pedidos`);
  await phone.goto(`${STORE}/cardapio`);
  await phone.waitForLoadState('networkidle');
  await panel.waitForLoadState('networkidle');

  d.say('Cliente abre o cardápio da Bella Napoli pelo celular');
  await d.pause(1500);
  await d.click(phone, phone.getByRole('button', { name: 'Só essenciais' }), 800);
  await d.scroll(phone, 500);
  await d.pause(800);
  await snap(phone, '01-cardapio');

  d.say('Escolhe a Pizza Meio a Meio');
  await d.click(phone, phone.getByText('Pizza Meio a Meio').first(), 1200);
  d.say('Tamanho Grande: até 3 sabores, cobrada pelo sabor mais caro');
  await d.click(phone, phone.getByRole('button', { name: /Grande/ }), 1200);
  await snap(phone, '03-grande');
  await d.scroll(phone, 300);
  d.say('Meio Calabresa, meio Camarão — o desenho divide a pizza');
  await d.click(phone, phone.getByRole('checkbox', { name: /Calabresa/ }), 900);
  await d.click(phone, phone.getByRole('checkbox', { name: /Camarão/ }), 1500);
  await d.scroll(phone, -420);
  await snap(phone, '05-desenho');
  await d.pause(1800);
  await d.scroll(phone, 750);
  d.say('Massa fina e borda de catupiry');
  await d.click(phone, phone.getByRole('radio', { name: /Fina e crocante/ }), 700);
  await d.click(phone, phone.getByRole('radio', { name: /Catupiry/ }), 900);
  await snap(phone, '06-opcoes');
  await d.click(phone, phone.getByRole('button', { name: /^Adicionar R\$/ }), 1500);
  await snap(phone, '07-sacola');

  d.say('Uma Coca-Cola 2L para acompanhar');
  await d.click(phone, phone.getByRole('tab', { name: 'Bebidas' }), 1200);
  await d.click(phone, phone.getByText('Coca-Cola 2L', { exact: true }).first(), 1000);
  await snap(phone, '08-coca');
  await d.click(phone, phone.getByRole('button', { name: /^Adicionar/ }).last(), 1200);

  d.say('Sacola: R$ 103,80 — hora de finalizar');
  await d.click(phone, phone.getByText(/Ver sacola/), 500);
  await expect(phone.getByRole('heading', { name: 'Finalizar pedido' })).toBeVisible();
  await d.pause(1500);
  await snap(phone, '09-checkout');

  d.say('Entrega na Bela Vista: a taxa sai pela área de entrega');
  await d.click(phone, phone.getByRole('button', { name: 'Entrega', exact: true }), 600);
  await d.type(phone, phone.getByLabel('CEP'), '01310200', 60);
  await d.type(phone, phone.getByLabel('Rua'), customer.street, 35);
  await d.type(phone, phone.getByLabel('Número'), customer.number, 60);
  await d.type(phone, phone.getByLabel('Bairro'), 'Bela Vista', 35);
  await d.type(phone, phone.getByLabel('Cidade'), 'São Paulo', 35);
  await d.type(phone, phone.getByLabel('UF'), 'SP', 60);
  await d.pause(1200);
  await snap(phone, '10-endereco');

  d.say('Nome, celular e pagamento em dinheiro com troco para R$ 150');
  await d.type(phone, phone.getByLabel('Nome'), customer.name, 45);
  await d.type(phone, phone.getByLabel('Celular com DDD'), customer.phone, 45);
  await d.click(phone, phone.getByRole('radio', { name: 'Dinheiro na entrega' }), 600);
  await d.type(phone, phone.getByLabel('Troco para quanto?'), '15000', 80);
  await d.pause(800);
  await snap(phone, '11-pagamento');

  d.say('Pedido enviado — a página acompanha o pedido sozinha');
  await d.click(phone, phone.getByRole('button', { name: /Fazer pedido/ }), 500);
  await expect(phone.getByText(/Pedido #\d+/)).toBeVisible();
  await d.pause(2500);
  await snap(phone, '12-acompanhamento');
  const number = (await phone.getByText(/Pedido #\d+/).first().textContent())!.match(/\d+/)![0];

  // Painel da pizzaria (atualiza sozinho): o pedido aparece em "Novos".
  const card = panel.locator('.MuiCard-root').filter({ hasText: `#${number}` });
  await expect(card).toBeVisible({ timeout: 30_000 });
  d.say(`Na pizzaria, o pedido #${number} chega na hora no painel`);
  await panel.mouse.move(700, 400, { steps: 10 });
  await d.pause(2500);
  await snap(panel, '13-painel-novo');

  d.say('A pizzaria aceita: o pedido vai para "Em preparo"');
  await d.click(panel, card.getByRole('button', { name: 'Aceitar' }), 2500);
  await expect(phone.getByText('Em preparo').first()).toBeVisible({ timeout: 30_000 });
  d.say('No celular da cliente, o acompanhamento muda sozinho');
  await d.pause(3500);

  d.say('Pizza pronta: escolhe o entregador');
  await d.click(panel, card.getByRole('button', { name: 'Pronto' }), 1500);
  await d.click(panel, card.getByLabel('Entregador'), 800);
  await d.click(panel, panel.getByRole('option', { name: 'Marcos' }), 1500);
  await snap(panel, '14-entregador');

  d.say('Saiu para entrega: a cliente vê quem está a caminho');
  await d.click(panel, card.getByRole('button', { name: 'Saiu para entrega' }), 1500);
  await expect(phone.getByText(/a caminho/).first()).toBeVisible({ timeout: 30_000 });
  await d.pause(3500);
  await snap(phone, '15-a-caminho');

  d.say('O entregador volta: a pizzaria marca como entregue');
  await d.click(panel, card.getByRole('button', { name: 'Entregue' }), 1500);
  await expect(phone.getByText(/Bom apetite/).first()).toBeVisible({ timeout: 30_000 });
  d.say('Pedido concluído — na loja e no celular da cliente');
  await d.pause(3500);
  await snap(phone, '16-concluido');
  await snap(panel, '17-painel-final');
  await d.finish();
});
