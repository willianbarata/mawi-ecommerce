# Relatório de Desenvolvimento — Antigravity (`feat/antigravity-f1`)

Relatório consolidado dos 4 itens atribuídos ao agente Antigravity na branch `feat/antigravity-f1`.

---

## 1. Resumo dos Itens de `docs/90-roadmap-checklists.md`

> Conforme restrição de execução paralela, `docs/90-roadmap-checklists.md` **não** foi editado diretamente para evitar conflito de merge com a branch principal. Abaixo estão os IDs concluídos que podem ser marcados como `[x]` no merge:

| ID | Descrição | Status |
|---|---|---|
| **F1-FE-09** | Console (`frontend/apps/console`): lista de tenants, detalhe, planos, perfis e métricas (MRR, trials, churn) | ✅ Concluído |
| **F1-FE-07** | Telas de campos personalizados, tipos de ativo e terminologia no backoffice (`frontend/apps/backoffice/src/app/(app)/configuracoes/...`) | ✅ Concluído |
| **F1-FE-03** | Painel inicial por perfil, com cards e checklist de ativação | ✅ Concluído |
| **F1-BE-03** | MFA TOTP no módulo `backend/src/Modules/Identity` (obrigatório para o console), com testes de unidade e de API | ✅ Concluído |

### O que ficou pendente na Fase F1 (fora do escopo desta tarefa)
- **F1-BE-10**: Cobrança mensal da assinatura via PSP e webhook (depende da escolha comercial do PSP — `F0-PR-02`; régua de inadimplência e modo somente leitura já estão prontos).
- **F1-BE-14**: *Impersonation* para suporte auditado e com aviso ao tenant.
- **F1-FE-10**: Seletor de unidade ativa no cabeçalho e busca universal (`Ctrl+K`).

---

## 2. Detalhamento por Item Implementado

### 2.1 F1-FE-09 — Console da Plataforma (`frontend/apps/console`)
- **Proxy BFF e Sessão (`src/app/api/auth/session/route.ts` e `src/app/api/bff/[...path]/route.ts`)**:
  - Repassa chamadas `/api/bff/api/v1/*` para a API .NET injetando o token JWT da equipe da plataforma (`scope=platform` + `amr=mfa`) via cookie `HttpOnly` (`orbe_console_session`) ou cabeçalho `Authorization`.
- **Estrutura de navegação mobile-first (`src/app/ConsoleShell.tsx`)**:
  - Utiliza `AppShell` e `OfflineBanner` de `@orbe/ui` com tema `PLATFORM_BRAND` (drawer lateral no desktop e bottom navigation no celular) para **Visão geral**, **Tenants**, **Planos** e **Perfis e segmentos**.
- **Visão geral e Métricas (`src/app/page.tsx` e `src/features/console/metrics.ts`)**:
  - Cálculo de **MRR** (soma das assinaturas `Active` e `PastDue` cruzadas com o preço mensal do plano em `/api/v1/public/platform/catalog`), **Tenants ativos**, **Em trial (14 dias)** e **Churn (30 dias)**.
  - Alerta da régua de inadimplência (RN-PLT-02: aviso +1d, somente leitura +10d, suspenso +30d) e botão para acionar `POST /api/v1/console/dunning/run`.
- **Lista e Detalhe de Tenants (`src/app/tenants/page.tsx` e `src/features/console/TenantDetailDialog.tsx`)**:
  - Busca com debounce, filtro por status (`Trial`, `Active`, `PastDue`, `ReadOnly`, `Suspended`, `Canceled`) e paginação no servidor via `useConsoleSearchTenants`.
  - Diálogo responsivo exibindo plano contratado, limites, perfil de negócio, datas e ações administrativas (`POST /api/v1/console/tenants/{id}/status/{activate|past-due|cancel}`) com confirmação para cancelamento.
- **Planos (`src/app/planos/page.tsx`)**: cartões dos planos (`Essencial`, `Profissional`, `Completo`), limites de módulos comerciais, usuários e unidades, além da distribuição de contas e MRR por plano.
- **Perfis e Segmentos (`src/app/perfis/page.tsx`)**: listagem dos 12 perfis de negócio (`P01` a `P12`) com módulos padrão e terminologia, mais simulador de busca sem acento entre os ~200 segmentos (`useSearchSegments`).
- **Testes de unidade**: `src/features/console/metrics.test.ts` (3 testes passando).

### 2.2 F1-FE-07 — Campos personalizados, Tipos de ativo e Terminologia (`frontend/apps/backoffice`)
- **Menu de Configurações (`src/app/(app)/configuracoes/page.tsx`)**: adicionados os cartões de navegação para **Terminologia**, **Campos personalizados** e **Tipos de ativo**.
- **Campos personalizados (`src/app/(app)/configuracoes/campos-personalizados/page.tsx`)**:
  - Filtro por entidade-alvo (`customer`, `product`, `asset`, `service_order`, `appointment`, `order`).
  - Criação e edição via `useListCustomFields`, `createCustomField` e `updateCustomField`, com geração automática de chave `snake_case` a partir do rótulo em português, tipos (`Text`, `Number`, `Date`, `Select`, `Boolean`, `File`), opções separadas por vírgula, obrigatoriedade, visibilidade pública e ordem.
  - Alternância de ativo/oculto respeitando **RN-ORG-03** (desativar oculta o campo sem apagar dados).
- **Tipos de ativo do cliente (`src/app/(app)/configuracoes/tipos-ativo/page.tsx`)**:
  - Exibe os tipos de ativo habilitados na conta (`useListAssetTypes`) com seus campos, obrigatoriedade e indicação de criptografia em campos sensíveis (ex.: senha/padrão de aparelho).
  - Catálogo dos 8 presets (`vehicle`, `motorcycle`, `device`, `pet`, `property`, `equipment`, `dependent`, `generic`) para ativação com 1 clique (`addAssetTypePreset`).
- **Terminologia (`src/app/(app)/configuracoes/terminologia/page.tsx`)**:
  - Edição dos 12 termos (singular e plural) agrupados por área de negócio, sugestões rápidas por nicho (Pet shop, Clínica/Saúde, Oficina, Escola) e botão de restaurar padrão do perfil.
  - Gravação via `updateOrgSettings` preservando as configurações visuais de aparência e atualizando o contexto SSR do `next-intl`.
- **Testes de unidade**: `src/features/settings/organizationConfig.test.ts` (3 testes passando).

### 2.3 F1-FE-03 — Painel Inicial por Perfil e Checklist de Ativação (`frontend/apps/backoffice`)
- **Presets de painel por perfil (`src/features/dashboard/profileDashboard.ts`)**:
  - Configuração dedicada para os 12 perfis (`food_service`, `retail`, `auto_parts`, `grocery`, `beauty_wellness`, `health`, `repair_shop`, `field_service`, `rental_booking`, `education`, `professional_services`, `wholesale`), selecionando os 4 KPIs principais e 4 atalhos operacionais mais relevantes para cada perfil.
  - Uso da terminologia dinâmica do perfil (`t('nav.catalog')`, `t('nav.customers')`, `t('nav.schedule')`, `t('nav.serviceOrders')`) e contagens reais vindas da API (`useSearchCatalogItems`, `useSearchCustomers`, `useGetStockAlerts`).
- **Checklist de ativação (`src/app/(app)/inicio/page.tsx`)**:
  - Barra de progresso e 5 passos verificados automaticamente contra os dados reais do tenant:
    1. Completar dados da unidade e horário (`useListEstablishments`);
    2. Personalizar marca e terminologia (`useGetOrgSettings`);
    3. Cadastrar primeiros itens no catálogo (`useSearchCatalogItems`);
    4. Registrar primeiro cliente (`useSearchCustomers`);
    5. Convidar equipe e definir permissões (`useListMembers`).
  - Banner contextual de período de teste (`Trial`), alerta de conta em modo somente leitura (`!tenant.allowsWrites` — RN-PLT-02) e alerta de estoque mínimo/validade.
- **Testes de unidade**: `src/features/dashboard/profileDashboard.test.ts` (2 testes passando).

### 2.4 F1-BE-03 — MFA TOTP no Módulo Identity (`backend/src/Modules/Identity`)
- **Domínio (`TotpAuthenticator.cs` e `User.cs`)**:
  - Implementação pura em C# do algoritmo **TOTP RFC 6238** (HMAC-SHA1, 6 dígitos, passo de 30 s, tolerância de ±1 janela e comparação em tempo constante via `CryptographicOperations.FixedTimeEquals`) e codificação **Base32 RFC 4648** — sem adicionar nenhuma biblioteca externa.
  - Geração de URI `otpauth://totp/Orbe:{conta}?secret=...&issuer=Orbe&algorithm=SHA1&digits=6&period=30` compatível com Google Authenticator, Microsoft Authenticator, Authy e 1Password.
  - Métodos de domínio em `User`: `BeginMfaSetup()`, `ConfirmMfaSetup(code, now)`, `VerifyMfaCode(code, now)` e `DisableMfa()`.
- **Casos de uso e Endpoints (`AuthUseCases.cs` e `IdentityModule.cs`)**:
  - `POST /api/v1/me/mfa/setup`: valida a senha atual, gera segredo Base32 pendente e retorna `{ secret, otpAuthUri, issuer, accountName }`.
  - `POST /api/v1/me/mfa/confirm`: valida o código de 6 dígitos, ativa o MFA no usuário e grava trilha de auditoria `identity.mfa_enabled`.
  - `POST /api/v1/me/mfa/disable`: exige senha atual + código TOTP válido, desativa o MFA e grava auditoria `identity.mfa_disabled`.
  - `POST /api/v1/auth/login`: aceita `mfaCode` opcional. Se o usuário tem `MfaEnabled = true` e não informa o código, retorna `401` com `code = "identity.auth.mfa_required"`. Se o código for inválido, contabiliza falha de login (respeitando o bloqueio após 5 tentativas de **RN-IAM-02**) e retorna `identity.auth.mfa_invalid_code`.
  - `GET /api/v1/me/context`: inclui `mfaEnabled` no `MeContextDto`.
- **Obrigatoriedade de MFA no Console (`Orbe.Web`)**:
  - `JwtTokenIssuer` emite a claim `amr = "mfa"` quando o usuário autenticado possui MFA ativo.
  - A policy `PlatformAdmin.Policy` (`platform-admin`) exige tanto `scope = "platform"` quanto `amr = "mfa"`.
- **Migração EF Core (`IdentityDbContext`)**:
  - Criada a migração `20261126204423_AddUserMfaTotp` apenas no módulo `Identity`, adicionando `mfa_enabled`, `mfa_secret`, `mfa_pending_secret` e `mfa_enabled_at` na tabela `identity.users`.
- **Integração Frontend (Login e Minha Conta)**:
  - `frontend/apps/backoffice/src/app/(auth)/login/page.tsx`: exibe automaticamente o campo de código MFA de 6 dígitos quando a API responde `identity.auth.mfa_required`.
  - `frontend/apps/backoffice/src/app/(app)/configuracoes/minha-conta/page.tsx`: cartão **Verificação em duas etapas (MFA TOTP)** para configurar, confirmar e desativar o autenticador.
- **Testes automatizados**:
  - Unidade (`IdentityDomainTests.cs`): `Totp_rfc6238_gera_e_valida_codigo_com_janela_de_relogio` e `Fluxo_mfa_no_usuario_inicia_confirma_valida_e_desativa`.
  - Integração de API (`IdentityEndpointTests.cs` e `PlatformEndpointTests.cs`): `Mfa_totp_configura_exige_no_login_e_desativa` e `Console_exige_escopo_da_plataforma_e_mfa_mesmo_para_proprietario`.

---

## 3. Decisões Técnicas Tomadas Sozinho

1. **TOTP RFC 6238 nativo sem dependências externas**: implementado com `System.Security.Cryptography.HMACSHA1` e `CryptographicOperations.FixedTimeEquals` diretamente em `Orbe.Modules.Identity.Domain`. Evita dependências de terceiros e mantém o domínio 100% puro.
2. **Não alteração de `frontend/packages/ui` nem de `frontend/packages/api-client`**:
   - Todos os componentes necessários foram compostos com `@orbe/ui` e MUI nos próprios apps (`console` e `backoffice`).
   - Sugestão futura para `@orbe/ui`: extrair `ActivationChecklistCard` (usado no painel inicial) e `OtpCodeField` (input numérico de 6 dígitos para TOTP) para o pacote `@orbe/ui`.
   - Para evitar conflito no pacote compartilhado `frontend/packages/api-client`, as chamadas dos novos endpoints `/api/v1/me/mfa/*` na tela Minha Conta usam o mutator `orbeFetch` de `@orbe/api-client` (sem `fetch` manual). Quando o `api-client` for regenerado na branch principal, os hooks gerados `useBeginMfaSetup`, `useConfirmMfaSetup` e `useDisableMfa` poderão substituir essas chamadas diretamente.
3. **Obrigatoriedade de MFA no Console via claim `amr=mfa`**: a política `platform-admin` em `WebComposition.cs` agora valida `RequireClaim("scope", "platform")` e `RequireClaim("amr", "mfa")`, garantindo no nível de autorização da API que nenhum token sem MFA acesse `/api/v1/console/*`.

---

## 4. Como Testar

### Backend (compilação e suíte completa com Testcontainers na porta 5433)
```powershell
cd backend
dotnet build
dotnet test
```
Resultado verificado: **0 avisos, 0 erros, 380 testes aprovados** (44 SharedKernel + 3 Application + 40 Architecture + 28 Identity.Unit + 20 Platform.Unit + 7 Organization.Unit + 25 Catalog.Unit + 12 Inventory.Unit + 7 Customers.Unit + 8 Files.Unit + 10 Infrastructure.Integration + 176 Api.Integration & TenantIsolation).

### Frontend (lint, typecheck e testes Vitest em todos os pacotes)
```powershell
cd frontend
npx -y pnpm@10.10.0 turbo lint typecheck test
```
Resultado verificado: **24/24 tarefas concluídas com sucesso**.

### Teste manual (portas isoladas 5090 e 3010)
```powershell
# Terminal 1 — API na porta 5090
cd backend
dotnet run --project src/Host/Orbe.Api -- migrate
dotnet run --project src/Host/Orbe.Api --no-launch-profile --urls http://localhost:5090

# Terminal 2 — Backoffice ou Console na porta 3010
cd frontend
$env:ORBE_API_URL="http://localhost:5090"
npx -y pnpm@10.10.0 --filter @orbe/backoffice exec next dev --port 3010
# ou para o Console:
npx -y pnpm@10.10.0 --filter @orbe/console exec next dev --port 3010
```
