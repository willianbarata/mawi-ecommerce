import { expect, test, type Page } from '@playwright/test';

const DEMO_TENANT = '0193a000-0000-7000-8000-000000000001';

async function login(page: Page) {
  await page.goto('/login');
  await page.getByLabel('Tenant (UUID)').fill(DEMO_TENANT);
  await page.getByRole('button', { name: 'Entrar' }).click();
  // Em modo dev o Next compila a página no primeiro acesso: tolerância maior.
  await page.waitForURL('**/inicio', { timeout: 60_000 });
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

test.describe('itens (usuário logado)', () => {
  test.beforeEach(async ({ page }) => login(page));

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
    await expect(page.getByText('R$ 12,90').first()).toBeVisible();
  });

  test('validação mostra erro em português', async ({ page }) => {
    const dialog = await openNewItemDialog(page);
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(dialog.getByText('Informe o nome.')).toBeVisible();
  });
});
