import { expect, test, type APIRequestContext } from '@playwright/test';
import { goto } from './helpers';

/**
 * Fluxo crítico 10 (docs/60 §1.2, F11-QA-01): segmento → campanha → envio pelo WhatsApp (provedor simulado)
 * respeitando o consentimento: quem não autorizou fica de fora, com o motivo.
 */
const api = (path: string) => `/api/bff/api/v1${path}`;

async function ok(response: Awaited<ReturnType<APIRequestContext['post']>>) {
  expect(response.ok(), await response.text()).toBeTruthy();
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

test('Fluxo 10: segmento, campanha e envio respeitando o consentimento', async ({ page }) => {
  test.setTimeout(120_000);
  const stamp = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  expect(
    (await page.request.post('/api/auth/signup', {
      data: { businessName: `Loja CRM E2E ${stamp}`, profileCode: 'retail', ownerName: 'Dono', email: `crm${stamp}@teste.com.br`, password: 'Senha123' },
    })).status(),
  ).toBe(201);

  // Três clientes; dois autorizaram ofertas no WhatsApp. Sem horário de silêncio para o teste não depender da hora.
  await ok(await page.request.put(api('/crm/settings'), { data: { marketingIntervalDays: 3, quietStartHour: 0, quietEndHour: 0, surveyEnabled: true, surveyDelayHours: 24, surveyCooldownDays: 30, attributionDays: 7 } }));
  for (const [i, consent] of [[1, true], [2, true], [3, false]] as const) {
    const id = await ok(await page.request.post(api('/customers'), { data: { type: 'Individual', name: `Cliente Fluxo Dez ${i}`, phone: `1197000000${i}`, allowDuplicate: true } }));
    if (consent) {
      await ok(await page.request.post(api(`/customers/${id}/consents`), { data: { purpose: 'marketing_whatsapp', granted: true, channel: 'balcao', text: 'Aceito ofertas no WhatsApp.' } }));
    }
  }

  // Segmento pelo construtor: a contagem aparece na hora.
  await goto(page, '/crm?aba=segmentos');
  await page.getByRole('button', { name: 'Novo segmento' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Nome do segmento').fill('Todos os clientes');
  await expect(dialog.getByText(/3 Clientes no segmento/)).toBeVisible({ timeout: 15_000 });
  await dialog.getByRole('button', { name: 'Salvar' }).click();
  await expect(dialog).toBeHidden();

  // Campanha pelo assistente: público → mensagem → oferta → agendar → revisar.
  await goto(page, '/crm?aba=campanhas');
  await page.getByRole('button', { name: 'Nova campanha' }).click();
  const wizard = page.getByRole('dialog');
  await wizard.getByLabel('Nome da campanha').fill('Oferta da semana');
  await wizard.getByLabel('Segmento').click();
  await page.getByRole('option', { name: 'Todos os clientes' }).click();
  await wizard.getByRole('button', { name: 'Avançar' }).click();
  await wizard.getByLabel('Mensagem').fill('Oi {nome}! Use o cupom {cupom} nesta semana.');
  await wizard.getByRole('button', { name: 'Avançar' }).click();
  await wizard.getByLabel('Cupom (opcional)').fill('semana10');
  await wizard.getByRole('button', { name: 'Avançar' }).click();
  await wizard.getByRole('button', { name: 'Avançar' }).click();
  await expect(wizard.getByText('Oi Maria! Use o cupom SEMANA10 nesta semana.')).toBeVisible();
  await wizard.getByRole('button', { name: 'Confirmar' }).click();
  await expect(wizard).toBeHidden();

  // Resultado: 2 enviadas e 1 excluída por falta de consentimento.
  await expect(page.getByText(/2 enviadas · 1 excluídas/)).toBeVisible({ timeout: 15_000 });
  await page.getByText('Oferta da semana').click();
  await expect(page.getByRole('dialog').getByText('Sem consentimento para WhatsApp: 1')).toBeVisible();
  await expect(page.getByRole('dialog').getByText(/Cliente Fluxo Dez 3 — Sem consentimento para WhatsApp/)).toBeVisible();
});
