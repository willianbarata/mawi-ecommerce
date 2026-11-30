import { expect, test, type APIRequestContext } from '@playwright/test';
import { goto } from './helpers';

/**
 * Fluxo crítico 6 (docs/60 §1.2, F9-QA-02): agendamento online com sinal → confirmação do sinal → check-in →
 * conclusão → comissão. Empresa nova por execução (cadastro pelo BFF); a loja roda em :3001 com domínio *.localhost.
 */
const api = (path: string) => `/api/bff/api/v1${path}`;

async function ok(response: Awaited<ReturnType<APIRequestContext['post']>>) {
  expect(response.ok(), await response.text()).toBeTruthy();
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

test('Fluxo 6: agendamento online com sinal até a comissão do profissional', async ({ page, browserName }) => {
  test.skip(browserName === 'webkit', 'Loja em *.localhost: o WebKit do Windows não resolve subdomínios de localhost.');
  const stamp = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  const host = `e2e${stamp}.localhost`;
  expect(
    (await page.request.post('/api/auth/signup', {
      data: { businessName: `Barbearia E2E ${stamp}`, profileCode: 'beauty_wellness', ownerName: 'Dono', email: `agenda${stamp}@teste.com.br`, password: 'Senha123' },
    })).status(),
  ).toBe(201);

  // Preparação pelo BFF (mesma sessão do painel): loja publicada, serviço com sinal de 30% e barbeiro com 40%.
  await ok(await page.request.put(api('/storefront'), { data: { name: 'Barbearia E2E', type: 'Ecommerce', primaryDomain: host } }));
  await ok(await page.request.post(api('/storefront/publish')));
  const serviceId = await ok(await page.request.post(api('/catalog/items'), { data: { type: 'Service', name: 'Corte + barba', price: 100, unit: 'UN', trackStock: false, channels: ['scheduling'] } }));
  await ok(await page.request.put(api('/scheduling/services'), { data: { itemId: serviceId, durationMinutes: 50, bufferMinutes: 10, depositPercent: 30, onlineBooking: true } }));
  const hours = [0, 1, 2, 3, 4, 5, 6].map((day) => ({ day, start: '08:00', end: '20:00' }));
  await ok(await page.request.post(api('/scheduling/professionals'), { data: { name: 'Bruno E2E', commissionPercent: 40, hours, color: null } }));

  // Loja: cliente escolhe o serviço, amanhã, o primeiro horário, e fica "Aguardando o sinal".
  await goto(page, `http://${host}:3001/agendar`);
  await page.getByText('Corte + barba').click();
  const tomorrow = new Date(Date.now() + 86_400_000);
  const chip = `${String(tomorrow.getDate()).padStart(2, '0')}/${String(tomorrow.getMonth() + 1).padStart(2, '0')}`;
  await page.getByRole('button', { name: chip, exact: true }).click();
  await page.getByRole('button', { name: /^\d{2}:\d{2}$/ }).first().click();
  await page.getByLabel('Seu nome').fill('Cliente Fluxo Seis');
  await page.getByLabel('Celular com DDD').fill('11955554321');
  await page.getByRole('button', { name: 'Confirmar agendamento' }).click();
  await page.waitForURL(/\/reserva\/[0-9a-f]{32}$/, { timeout: 60_000 });
  await expect(page.getByText('Aguardando o sinal')).toBeVisible();

  // Painel: sinal pago → chegou → concluir (cobra o restante: R$ 70).
  await goto(page, '/agenda?aba=dia');
  const isoTomorrow = `${tomorrow.getFullYear()}-${String(tomorrow.getMonth() + 1).padStart(2, '0')}-${chip.slice(0, 2)}`;
  await page.getByLabel('Data').first().fill(isoTomorrow);
  const card = page.getByText(/· Cliente Fluxo Seis/).first();
  const dialog = page.getByRole('dialog');
  for (const action of ['Sinal pago', 'Chegou']) {
    await card.click();
    await dialog.getByRole('button', { name: action, exact: true }).click();
    await expect(dialog).toBeHidden();
  }
  await card.click();
  await dialog.getByRole('button', { name: /^Concluir/ }).click();
  await expect(dialog).toBeHidden();

  // Comissão: 40% do total da venda (R$ 100) = R$ 40,00 (o sinal entra como pagamento, não reduz a base).
  await goto(page, '/agenda?aba=comissoes');
  await expect(page.getByText(/Total: R\$\s?40,00/)).toBeVisible();
});
