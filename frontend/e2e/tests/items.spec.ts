import { expect, test, type Locator, type Page } from '@playwright/test';

/**
 * Preenche campos e confirma os valores, repetindo até estabilizar: em navegadores lentos (WebKit no celular,
 * modo dev) o React pode hidratar depois do primeiro preenchimento e zerar campos controlados.
 */
async function fillStable(fields: [Locator, string][]) {
  await expect(async () => {
    for (const [locator, value] of fields) {
      if ((await locator.inputValue()) !== value) await locator.fill(value);
    }
    for (const [locator, value] of fields) await expect(locator).toHaveValue(value, { timeout: 1_000 });
  }).toPass({ timeout: 30_000 });
}

const PASSWORD = 'Senha123';

/** Cria uma conta nova pelo BFF (mesmo caminho do assistente) — já deixa a sessão nos cookies. */
async function signupViaApi(page: Page, profileCode = 'food_service') {
  const email = `e2e${Date.now()}${Math.floor(Math.random() * 1000)}@teste.com.br`;
  const response = await page.request.post('/api/auth/signup', {
    data: { businessName: `Pizzaria E2E ${Date.now()}`, profileCode, ownerName: 'Dono E2E', email, password: PASSWORD },
  });
  expect(response.status()).toBe(201);
  return email;
}

async function openNewItemDialog(page: Page) {
  await page.goto('/itens');
  await expect(page.getByRole('heading', { name: 'Itens' })).toBeVisible({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Novo item' }).filter({ visible: true }).first().click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  return dialog;
}

test('rota protegida sem sessão volta para o login', async ({ page }) => {
  await page.goto('/itens');
  await page.waitForURL('**/login', { timeout: 60_000 });
  await expect(page.getByRole('heading', { name: 'Entrar' })).toBeVisible();
});

test('cadastro pelo assistente e login com e-mail e senha', async ({ page }) => {
  const email = `wizard${Date.now()}@teste.com.br`;
  await page.goto('/cadastro');
  await page.waitForLoadState('networkidle'); // espera a hidratação do React antes de digitar
  await fillStable([
    [page.getByLabel('Seu nome'), 'Maria Teste'],
    [page.getByLabel('E-mail', { exact: true }), email],
    [page.locator('input[autocomplete="new-password"]'), PASSWORD],
  ]);
  await page.getByRole('button', { name: 'Continuar' }).click();

  await page.getByLabel('Nome do negócio').fill(`Barbearia da Maria ${Date.now()}`);
  await page.getByRole('combobox', { name: /Segmento/ }).fill('barbe');
  await page.getByRole('option', { name: /Barbearias/ }).click();
  await page.getByRole('button', { name: 'Criar conta' }).click();

  await expect(page.getByRole('heading', { name: 'Escolha a cor da sua marca' })).toBeVisible({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Continuar' }).click();
  await expect(page.getByRole('heading', { name: 'Tudo pronto!' })).toBeVisible();
  await page.getByRole('button', { name: 'Ir para o painel' }).click();
  await page.waitForURL('**/inicio', { timeout: 60_000 });

  // Sai e entra de novo com as credenciais criadas.
  await page.request.post('/api/auth/logout');
  await page.goto('/login');
  await page.waitForLoadState('networkidle');
  await fillStable([
    [page.getByLabel('E-mail ou celular'), email],
    [page.locator('input[autocomplete="current-password"]'), PASSWORD],
  ]);
  await page.getByRole('button', { name: 'Entrar' }).click();
  await page.waitForURL('**/inicio', { timeout: 60_000 });
});

test('login com senha errada mostra mensagem em português', async ({ page }) => {
  const email = await signupViaApi(page);
  await page.request.post('/api/auth/logout');
  await page.goto('/login');
  await page.waitForLoadState('networkidle');
  await fillStable([
    [page.getByLabel('E-mail ou celular'), email],
    [page.locator('input[autocomplete="current-password"]'), 'Errada123'],
  ]);
  await page.getByRole('button', { name: 'Entrar' }).click();
  await expect(page.getByText('E-mail/celular ou senha incorretos.')).toBeVisible();
});

test.describe('itens (usuário logado)', () => {
  test.beforeEach(async ({ page }) => {
    await signupViaApi(page);
  });

  test('cria um item e ele aparece na lista', async ({ page }, testInfo) => {
    const name = `Item E2E ${testInfo.project.name} ${Date.now()}`;
    const dialog = await openNewItemDialog(page);

    await dialog.getByRole('textbox', { name: 'Nome' }).fill(name);
    const price = dialog.getByRole('textbox', { name: 'Preço' });
    await price.fill('1290');
    await expect(price).toHaveValue('R$ 12,90');
    await dialog.getByRole('button', { name: 'Salvar' }).click();

    await expect(page.getByText('Item criado.')).toBeVisible();
    await page.getByRole('searchbox', { name: 'Buscar por nome' }).fill(name);
    await expect(page.getByText(name)).toBeVisible();
  });

  test('validação mostra erro em português', async ({ page }) => {
    const dialog = await openNewItemDialog(page);
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(dialog.getByText('Informe o nome.')).toBeVisible();
  });

  test('configurações: adiciona pessoa à equipe e liga um módulo', async ({ page }) => {
    await page.goto('/configuracoes/equipe');
    await page.getByRole('button', { name: 'Adicionar' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Nome').fill('Garçom Teste');
    await dialog.getByLabel('E-mail').fill(`garcom${Date.now()}@teste.com.br`);
    await dialog.getByLabel('Senha inicial').fill('Garcom123');
    await dialog.getByLabel('Garçom').check();
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByText('Pessoa adicionada à equipe.')).toBeVisible();
    await expect(page.getByText('Garçom Teste')).toBeVisible();

    await page.goto('/configuracoes/modulos');
    const crm = page.getByRole('switch', { name: 'CRM' });
    await expect(crm).not.toBeChecked({ timeout: 30_000 });
    await crm.click();
    await expect(crm).toBeChecked();
  });
});
