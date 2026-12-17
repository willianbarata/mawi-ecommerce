import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Loja virtual — Moda Urbana Store (F4).
 * Esquerda: a cliente busca, filtra, escolhe cor e tamanho, aplica cupom, calcula o frete e paga no Pix.
 * Direita: a loja vê o pedido chegar no painel; o pagamento confirma sozinho e a página da cliente muda.
 */
const PANEL = 'http://localhost:3000';
const STORE = 'http://modaurbana.localhost:3001';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.modaurbana@mawi.test', password: 'Demo@2026' };

const CUSTOMERS = [
  { name: 'Fernanda Lopes', phone: '11991112201', email: 'fernanda.lopes@exemplo.com.br' },
  { name: 'Mariana Castro', phone: '11991112202', email: 'mariana.castro@exemplo.com.br' },
  { name: 'Débora Siqueira', phone: '11991112203', email: 'debora.siqueira@exemplo.com.br' },
  { name: 'Carolina Prado', phone: '11991112204', email: 'carolina.prado@exemplo.com.br' },
];

/** Cena: pedidos online ainda não pagos das clientes fictícias (gravações anteriores) recebem o Pix, como num dia normal. */
async function prepareScene() {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const names = new Set(CUSTOMERS.map((c) => c.name));
  const page = await (await api.get(`${API}/sales/orders?pageSize=100`, { headers })).json();
  for (const o of page.items as Array<{ id: string; customerName: string | null; status: string; paymentStatus: string; total: number }>) {
    if (o.customerName && names.has(o.customerName) && o.paymentStatus === 'Unpaid' && o.status !== 'Canceled') {
      await api.post(`${API}/sales/orders/${o.id}/payments`, { headers, data: { method: 'Pix', amount: o.total } });
    }
  }
  await api.dispose();
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/loja/${name}.png` });
}

test('loja', async ({ browser }) => {
  await prepareScene();
  const login = await browser.newContext();
  const res = await (await login.newPage()).request.post(`${PANEL}/api/auth/login`, { data: OWNER });
  expect(res.ok()).toBeTruthy();
  const storageState = await login.storageState();
  await login.close();

  const customer = CUSTOMERS[Math.floor(Date.now() / 1000) % CUSTOMERS.length];
  const d = new Director('loja');
  const phone = await d.screen(browser, 'cliente', { width: 390, height: 844, isMobile: true, deviceScaleFactor: 1 });
  const panel = await d.screen(browser, 'loja', { width: 1440, height: 810, storageState });

  await panel.goto(`${PANEL}/vendas`);
  await phone.goto(`${STORE}/`);
  await phone.waitForLoadState('networkidle');
  await expect(panel.getByRole('heading', { level: 1 })).toBeVisible({ timeout: 60_000 });
  await panel.getByRole('button', { name: 'Recebidos', exact: true }).click(); // fora do corte do vídeo

  d.say('Cliente entra na loja da Moda Urbana pelo celular');
  await d.pause(1500);
  const consent = phone.getByRole('button', { name: 'Só essenciais' });
  if (await consent.isVisible()) await d.click(phone, consent, 800);
  await d.scroll(phone, 600);
  await d.pause(800);
  await snap(phone, '01-home');
  await d.scroll(phone, -600);

  d.say('Busca "camiseta": as sugestões aparecem enquanto digita');
  await d.type(phone, phone.getByRole('combobox', { name: 'Buscar produtos' }), 'camis', 110);
  await d.pause(1500);
  await snap(phone, '02-autocomplete');
  await phone.keyboard.press('Enter');
  await phone.waitForURL(/\/busca\?q=camis/);
  await d.pause(1500);
  await snap(phone, '03-busca');

  d.say('Filtra pela cor: só o que tem azul');
  await d.click(phone, phone.getByRole('button', { name: 'Filtrar' }), 1000);
  await d.click(phone, phone.getByRole('presentation').getByRole('button', { name: /^Azul/ }), 1500);
  await snap(phone, '04-filtro');
  await d.click(phone, phone.getByRole('button', { name: /^Ver 1 produto/ }), 1200);

  d.say('Página do produto: fotos, preço promocional e grade de cor e tamanho');
  await d.click(phone, phone.getByText('Camiseta Básica Algodão').first(), 500);
  await phone.waitForURL(/\/p\//);
  await d.pause(2000);
  await snap(phone, '05-produto');
  await d.scroll(phone, 350);
  await snap(phone, '06-grade');

  d.say('Cor azul, tamanho M — mostra só o que tem em estoque');
  await d.click(phone, phone.getByRole('button', { name: 'M', exact: true }), 1000);
  await d.click(phone, phone.getByRole('button', { name: 'Adicionar ao carrinho' }), 1500);
  await snap(phone, '07-carrinho');
  d.say('Carrinho pronto: finalizar compra');
  await d.click(phone, phone.getByRole('link', { name: 'Finalizar compra' }).or(phone.getByRole('button', { name: 'Finalizar compra' })).first(), 500);
  await phone.waitForURL(/checkout/);
  await d.pause(1500);
  await snap(phone, '08-checkout');

  d.say('Dados de contato — sem criar conta');
  await d.type(phone, phone.getByLabel('Nome completo'), customer.name, 45);
  await d.type(phone, phone.getByLabel('Celular (WhatsApp)'), customer.phone, 45);
  await d.type(phone, phone.getByLabel('E-mail (opcional)'), customer.email, 25);

  d.say('CEP: as opções de frete aparecem na hora');
  await d.type(phone, phone.getByLabel('CEP'), '04538133', 70);
  await d.pause(2000);
  const fill = async (label: string, value: string) => {
    const f = phone.getByRole('textbox', { name: label, exact: true });
    if (!(await f.inputValue())) await d.type(phone, f, value, 30);
  };
  await fill('Rua', 'Avenida Brigadeiro Faria Lima');
  await fill('Número', '3477');
  await fill('Bairro', 'Itaim Bibi');
  await fill('Cidade', 'São Paulo');
  await fill('UF', 'SP');
  await d.scroll(phone, 400);
  await snap(phone, '09-frete');

  d.say('Escolhe Sedex: chega em 2 dias úteis');
  await d.click(phone, phone.getByRole('radio', { name: /^Sedex/ }), 1000);
  await d.scroll(phone, 500);
  d.say('Resumo: camiseta R$ 59,90 + Sedex R$ 24,90');
  await d.pause(1500);
  await snap(phone, '10-resumo');

  d.say('Paga com Pix: o QR Code aparece na hora');
  await d.click(phone, phone.getByRole('button', { name: /^Fazer pedido/ }), 500);
  await phone.waitForURL(/pedido|obrigado/, { timeout: 30_000 });
  await d.pause(2500);
  await snap(phone, '11-pix');
  const number = (await phone.getByText(/Pedido #\d+/i).first().textContent())!.match(/\d+/)![0];

  d.say(`Na loja, o pedido #${number} já está em Vendas`);
  await panel.reload();
  await panel.waitForLoadState('networkidle');
  await panel.getByRole('button', { name: 'Recebidos', exact: true }).click();
  const row = panel.getByRole('gridcell', { name: `#${number}`, exact: true });
  await expect(row).toBeVisible();
  await panel.mouse.move(700, 300, { steps: 10 });
  await d.pause(2000);
  await snap(panel, '12-vendas');
  await d.click(panel, row, 500);
  await panel.waitForURL(/\/vendas\/[0-9a-f-]{36}/);
  await d.pause(1500);
  await snap(panel, '13-pedido');

  d.say('Cliente paga o Pix no app do banco (aqui, simulado em ambiente de teste)');
  await d.click(panel, panel.getByRole('button', { name: 'Cobrar no Pix' }), 1500);
  await snap(panel, '14-cobrar');
  await d.click(panel, panel.getByRole('button', { name: /Simular pagamento/ }), 1500);
  await expect(phone.getByText(/Pagamento confirmado/).first()).toBeVisible({ timeout: 30_000 });
  d.say('Pagamento confirmado: a página da cliente muda sozinha');
  await d.pause(3000);
  await snap(phone, '15-confirmado');
  const close = panel.getByRole('dialog').getByRole('button', { name: /Fechar|Concluir|OK/ }).first();
  if (await close.isVisible()) await d.click(panel, close, 800);
  await panel.reload();
  await panel.waitForLoadState('networkidle');
  d.say('No painel, o pedido aparece como pago — pronto para separar e enviar');
  await expect(panel.getByText('Pago').first()).toBeVisible();
  await panel.mouse.move(1100, 620, { steps: 10 });
  await d.pause(3500);
  await snap(panel, '16-pago');
  await d.finish();
});
