import { expect, request, test, type Page } from '@playwright/test';
import { Director } from './harness';

/**
 * Demonstração: Caixa (PDV) — Moda Urbana Store (F7).
 * A operadora abre o caixa, vende com leitor de código de barras, multiplicador e busca por nome (com grade),
 * recebe em Pix + dinheiro com troco, a NFC-e de homologação sai na hora e o caixa é fechado às cegas.
 */
const POS = 'http://localhost:3004';
const API = 'http://localhost:5080/api/v1';
const OWNER = { login: 'demo.modaurbana@mawi.test', password: 'Demo@2026' };
const CASHIER = { login: 'patricia.caixa@mawi.test', password: 'Demo@2026' };
const TERMINAL = 'Caixa 1';

/** Código de pareamento de uso único gerado como o dono faria no painel. */
async function pairingCode(): Promise<string> {
  const api = await request.newContext();
  const session = await (await api.post(`${API}/auth/login`, { data: OWNER })).json();
  const headers = { Authorization: `Bearer ${session.accessToken}` };
  const terminals: Array<{ id: string; name: string }> = await (await api.get(`${API}/pos/terminals`, { headers })).json();
  const terminal = terminals.find((t) => t.name === TERMINAL)!;
  const res = await (await api.post(`${API}/pos/terminals/${terminal.id}/pairing-code`, { headers, data: {} })).json();
  await api.dispose();
  return res.code as string;
}

async function snap(page: Page, name: string) {
  await page.screenshot({ path: `demos/out/caixa/${name}.png` });
}

test('caixa', async ({ browser }) => {
  const d = new Director('caixa');
  const pos = await d.screen(browser, 'caixa', { width: 1440, height: 810 });

  // Antes do corte: login da operadora e pareamento do aparelho com o "Caixa 1".
  await pos.goto(POS);
  await pos.getByLabel('Usuário (e-mail ou celular)').fill(CASHIER.login);
  await pos.getByLabel('Senha').fill(CASHIER.password);
  await pos.getByRole('button', { name: 'Entrar' }).click();
  const pair = pos.getByLabel('Código de pareamento');
  const openTitle = pos.getByText('Abrir o caixa');
  await expect(pair.or(openTitle).or(pos.getByRole('button', { name: 'Pagar' })).first()).toBeVisible({ timeout: 30_000 });
  if (await pair.isVisible()) {
    await pair.fill(await pairingCode());
    await pos.getByRole('button', { name: 'Parear' }).click();
  }
  const fund = pos.getByLabel('Fundo de troco');
  const searchBox = pos.getByPlaceholder(/Bipe, digite o código/).or(pos.getByLabel(/Bipe, digite o código/)).first();
  await expect(fund.or(searchBox).first()).toBeVisible({ timeout: 30_000 });
  await snap(pos, '01-inicio');

  if (await fund.isVisible()) {
    d.say('Patrícia abre o Caixa 1 com R$ 200 de fundo de troco');
    await d.click(pos, fund, 300);
    await fund.selectText();
    await fund.pressSequentially('20000', { delay: 110 });
    await d.type(pos, pos.getByLabel('Operador'), 'Patrícia', 70);
    await d.click(pos, pos.getByRole('button', { name: 'Abrir caixa' }), 1500);
  }
  const search = pos.getByPlaceholder(/Bipe, digite o código/).or(pos.getByLabel(/Bipe, digite o código/)).first();
  await expect(search).toBeVisible();
  await snap(pos, '02-venda');

  d.say('Bipa o boné no leitor de código de barras');
  await search.pressSequentially('7898357410015', { delay: 25 });
  await search.press('Enter');
  await d.pause(1500);
  d.say('3* antes do código: três kits de meia de uma vez');
  await search.pressSequentially('3*7898357410022', { delay: 25 });
  await search.press('Enter');
  await d.pause(1500);
  d.say('Busca pelo nome: a camiseta abre a grade de cor e tamanho');
  await search.pressSequentially('camiseta bás', { delay: 90 });
  await d.pause(1200);
  await search.press('Enter');
  await d.pause(1500);
  await snap(pos, '03-busca');
  await d.click(pos, pos.getByText('Camiseta Básica Algodão', { exact: true }).first(), 1200);
  await snap(pos, '04-grade');
  await d.click(pos, pos.getByRole('button', { name: /^M \/ Preto/ }), 1500);

  d.say('F6 para pagar: parte no Pix…');
  await pos.keyboard.press('F6');
  await d.pause(1500);
  await snap(pos, '05-pagamento');
  const pay = pos.getByRole('dialog');
  await d.click(pos, pay.getByRole('radio', { name: 'Pix', exact: true }), 500);
  for (const k of ['1', '0', '0']) await d.click(pos, pay.getByRole('button', { name: k, exact: true }), 250);
  await snap(pos, '06-pix-valor');
  await d.click(pos, pay.getByRole('button', { name: 'Lançar Pix' }), 1200);
  d.say('…e o resto em dinheiro: as notas sugeridas já calculam o troco');
  await d.click(pos, pay.getByRole('radio', { name: 'Dinheiro', exact: true }), 600);
  await snap(pos, '07-dinheiro');
  await d.click(pos, pay.getByRole('button', { name: 'R$ 200,00' }), 700);
  await d.click(pos, pay.getByRole('button', { name: 'Lançar Dinheiro' }), 1200);
  await snap(pos, '08-troco');
  d.say('Troco de R$ 50,50 em destaque — Enter finaliza');
  await d.pause(1500);
  await pos.keyboard.press('Enter');
  await expect(pos.getByText(/Venda nº \d+ concluída/)).toBeVisible({ timeout: 20_000 });
  d.say('Venda concluída com a NFC-e (homologação) e o cupom na fila da impressora');
  await d.pause(3000);
  await snap(pos, '09-concluida');
  await pos.keyboard.press('Enter');
  await d.pause(800);

  d.say('Fim do turno: fechamento cego — conta a gaveta sem ver o esperado');
  await d.click(pos, pos.getByRole('button', { name: 'Caixa' }), 800);
  await d.click(pos, pos.getByRole('menuitem', { name: 'Fechar o caixa' }), 1500);
  await snap(pos, '10-fechar');
  const close = pos.getByRole('dialog');
  for (const [note, qty] of [['R$ 200,00', '1'], ['R$ 100,00', '1'], ['R$ 20,00', '2'], ['R$ 5,00', '1'], ['R$ 2,00', '2']]) {
    await d.type(pos, close.getByLabel(note, { exact: true }), qty, 120);
  }
  await d.pause(800);
  await snap(pos, '11-contado');
  d.say('Só depois de fechar aparece esperado × contado: faltaram R$ 0,50');
  await d.click(pos, close.getByRole('button', { name: 'Fechar caixa' }), 2000);
  await d.pause(3500);
  await snap(pos, '12-fechado');
  await d.finish();
});
