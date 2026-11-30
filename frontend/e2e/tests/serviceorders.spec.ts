import { expect, test, type APIRequestContext } from '@playwright/test';
import { goto } from './helpers';

/**
 * Fluxo crítico 9 (docs/60 §1.2, F10-QA-02): OS aberta pela placa → orçamento → aprovação pelo link público →
 * execução com baixa da peça → entrega com NF-e das peças + NFS-e dos serviços (homologação, provedor simulado).
 */
const api = (path: string) => `/api/bff/api/v1${path}`;

async function ok(response: Awaited<ReturnType<APIRequestContext['post']>>) {
  expect(response.ok(), await response.text()).toBeTruthy();
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

test('Fluxo 9: OS pela placa até a entrega com NF-e e NFS-e', async ({ page, browserName }) => {
  test.skip(browserName === 'webkit', 'Loja em *.localhost: o WebKit do Windows não resolve subdomínios de localhost.');
  test.setTimeout(180_000);
  const stamp = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  const host = `os${stamp}.localhost`;
  const plate = `E${stamp.slice(-2)}T${stamp.slice(-4, -2)}9`.toUpperCase().slice(0, 7).padEnd(7, '0');
  expect(
    (await page.request.post('/api/auth/signup', {
      data: { businessName: `Oficina E2E ${stamp}`, profileCode: 'repair_shop', ownerName: 'Dono', email: `os${stamp}@teste.com.br`, password: 'Senha123' },
    })).status(),
  ).toBe(201);

  // Preparação pelo BFF: loja publicada, fiscal de homologação, peça com estoque, mão de obra e cliente com o carro.
  await ok(await page.request.put(api('/storefront'), { data: { name: 'Oficina E2E', type: 'Ecommerce', primaryDomain: host } }));
  await ok(await page.request.post(api('/storefront/publish')));
  await ok(await page.request.post(api('/fiscal/rules/presets')));
  const fiscal = { ncm: '87083090', cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null };
  const pad = await ok(await page.request.post(api('/catalog/items'), { data: { type: 'Product', name: 'Pastilha de freio', sku: `PF${stamp.slice(-6)}`, price: 300, unit: 'UN', trackStock: true, fiscal, channels: ['serviceorders', 'pos'] } }));
  await ok(await page.request.post(api('/inventory/movements'), { data: { itemId: pad, kind: 'InitialBalance', quantity: 4, unitCost: 150 } }));
  const labor = await ok(await page.request.post(api('/catalog/items'), { data: { type: 'Service', name: 'Troca de pastilhas', price: 200, unit: 'UN', trackStock: false, channels: ['serviceorders'] } }));
  const customer = await ok(await page.request.post(api('/customers'), { data: { type: 'Individual', name: 'Carlos Fluxo Nove', phone: '11955550909' } }));
  await ok(await page.request.post(api(`/customers/${customer}/assets`), { data: { assetType: 'vehicle', name: 'Gol prata', fields: { plate } } }));

  // Painel: Nova OS buscando pela placa; cliente e veículo vêm preenchidos.
  await goto(page, '/ordens-servico');
  await page.getByRole('button', { name: 'Nova OS' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel(/Buscar .* por nome, telefone, placa ou IMEI/).fill(plate);
  await page.getByRole('option', { name: /Carlos Fluxo Nove/ }).click();
  await dialog.getByLabel(/^(Veículo|Equipamento|Item do cliente)$/).click();
  await page.getByRole('option', { name: new RegExp(plate) }).click();
  await dialog.getByLabel(/^Relato do/).fill('Barulho ao frear');
  await dialog.getByRole('button', { name: 'Abrir OS' }).click();
  await page.waitForURL(/\/ordens-servico\/[0-9a-f-]{36}$/, { timeout: 60_000 });
  const osId = page.url().split('/').pop()!;
  await expect(page.getByText(new RegExp(`Gol prata · ${plate}`))).toBeVisible();

  // Orçamento: itens com preço do catálogo e envio do link.
  await ok(await page.request.post(api(`/service-orders/${osId}/items`), { data: { itemId: pad, quantity: 1 } }));
  await ok(await page.request.post(api(`/service-orders/${osId}/items`), { data: { itemId: labor, quantity: 1 } }));
  await page.reload();
  await page.getByRole('button', { name: 'Enviar orçamento', exact: true }).click();
  await expect(page.getByText(/Orçamento v1 enviado/).first()).toBeVisible();
  const quoteToken = (await ok(await page.request.get(api(`/service-orders/${osId}`)))).quoteToken as string;

  // Loja: o cliente aprova pelo link.
  await goto(page, `http://${host}:3001/orcamento/${quoteToken}`);
  await page.getByLabel('Seu nome').fill('Carlos');
  await page.getByRole('button', { name: 'Enviar minha resposta' }).click();
  await expect(page.getByText('Resposta enviada!')).toBeVisible();

  // Execução: aplicar a peça (baixa no estoque), concluir e entregar emitindo as notas.
  await goto(page, `/ordens-servico/${osId}`);
  await page.getByRole('button', { name: 'Iniciar execução' }).click();
  await page.getByRole('button', { name: 'Aplicar peça' }).click();
  await expect(page.getByText('Aplicada', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Concluir', exact: true }).click();
  await page.getByRole('button', { name: 'Entregar', exact: true }).click();
  const deliver = page.getByRole('dialog');
  await expect(deliver.getByText(/A pagar: R\$\s?500,00/)).toBeVisible();
  await deliver.getByLabel(/Emitir as notas/).check();
  await deliver.getByLabel(/CPF\/CNPJ do cliente/).fill('52998224725');
  await deliver.getByRole('button', { name: 'Receber e entregar' }).click();
  await expect(deliver).toBeHidden();
  await expect(page.getByText('Entregue').first()).toBeVisible();

  // Notas autorizadas em homologação: NF-e R$ 300 (peça) e NFS-e R$ 200 (serviço).
  await expect
    .poll(async () => (await ok(await page.request.get(api(`/service-orders/${osId}`)))).orderId as string | null, { timeout: 20_000 })
    .not.toBeNull();
  const orderId = (await ok(await page.request.get(api(`/service-orders/${osId}`)))).orderId as string;
  await expect
    .poll(async () => {
      const docs = (await ok(await page.request.get(api(`/fiscal/orders/${orderId}/documents`)))) as { type: string; status: string; total: number }[];
      return docs.filter((d) => d.status === 'Authorized').map((d) => `${d.type}:${d.total}`).sort().join(',');
    }, { timeout: 60_000 })
    .toBe('Nfe:300,Nfse:200');
  await page.reload();
  await expect(page.getByText('NF-e', { exact: true })).toBeVisible();
  await expect(page.getByText('NFS-e', { exact: true })).toBeVisible();
});
