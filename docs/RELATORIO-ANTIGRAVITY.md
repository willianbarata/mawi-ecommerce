# Relatório de Desenvolvimento — Antigravity (`feat/antigravity-f1`)

Relatório atualizado a cada item concluído conforme instruções de execução paralela.

---

## Status dos itens atribuídos (`docs/90-roadmap-checklists.md`)

| ID | Descrição | Status |
|---|---|---|
| **F1-FE-09** | Console (`frontend/apps/console`): lista de tenants, detalhe, planos, perfis e métricas (MRR, trials, churn) | ✅ Concluído |
| **F1-FE-07** | Telas de campos personalizados, tipos de ativo e terminologia no backoffice (`frontend/apps/backoffice/src/app/(app)/configuracoes/...`) | ✅ Concluído |
| **F1-FE-03** | Painel inicial por perfil, com cards e checklist de ativação | ✅ Concluído |
| **F1-BE-03** | MFA TOTP no módulo `backend/src/Modules/Identity` (obrigatório para o console), com testes de unidade e de API | 🔄 Em andamento |

---

## 1. F1-FE-09 — Console da Plataforma (`frontend/apps/console`)

### O que foi feito
- **Proxy BFF e Sessão do Console** (`src/app/api/auth/session/route.ts` e `src/app/api/bff/[...path]/route.ts`): repassa chamadas `/api/bff/api/v1/*` para a API .NET injetando o token JWT com `scope=platform` via cookie `HttpOnly` (`orbe_console_session`) ou cabeçalho `Authorization`.
- **Estrutura de navegação mobile-first (`ConsoleShell`)**: menu com `AppShell` de `@orbe/ui` (drawer lateral no desktop e bottom navigation no celular) para **Visão geral**, **Tenants**, **Planos** e **Perfis e segmentos**.
- **Visão geral e Métricas (`src/app/page.tsx` e `src/features/console/metrics.ts`)**:
  - Cálculo de **MRR** (soma das assinaturas `Active` e `PastDue` cruzadas com o preço mensal do plano em `/api/v1/public/platform/catalog`), **Tenants ativos**, **Em trial (14 dias)** e **Churn (30 dias)**.
  - Banner de alerta da régua de inadimplência (RN-PLT-02: aviso +1d, somente leitura +10d, suspenso +30d) e botão para acionar `POST /api/v1/console/dunning/run`.
- **Lista e Detalhe de Tenants (`src/app/tenants/page.tsx` e `src/features/console/TenantDetailDialog.tsx`)**:
  - Busca com debounce, filtro por status (`Trial`, `Active`, `PastDue`, `ReadOnly`, `Suspended`, `Canceled`) e paginação no servidor via `useConsoleSearchTenants`.
  - Diálogo responsivo de detalhe exibindo plano contratado, limites, perfil de negócio, datas e ações administrativas (`POST /api/v1/console/tenants/{id}/status/{activate|past-due|cancel}`) com confirmação para cancelamento.
- **Planos (`src/app/planos/page.tsx`)**: cartões dos planos (`Essencial`, `Profissional`, `Completo`), limites de módulos comerciais, usuários e unidades, além da contagem de contas e MRR por plano.
- **Perfis e Segmentos (`src/app/perfis/page.tsx`)**: listagem dos 12 perfis de negócio (`P01` a `P12`) com módulos padrão e terminologia, mais simulador de busca sem acento entre os ~200 segmentos (`useSearchSegments`).
- **Testes de unidade**: `src/features/console/metrics.test.ts` cobrindo cálculo de MRR, churn e mapeamento de status da régua de inadimplência.

---

## 2. F1-FE-07 — Campos personalizados, Tipos de ativo e Terminologia (`frontend/apps/backoffice`)

### O que foi feito
- **Menu de Configurações (`src/app/(app)/configuracoes/page.tsx`)**: adicionados os cartões de navegação para **Terminologia**, **Campos personalizados** e **Tipos de ativo**.
- **Campos personalizados (`src/app/(app)/configuracoes/campos-personalizados/page.tsx`)**:
  - Filtro por entidade-alvo (`customer`, `product`, `asset`, `service_order`, `appointment`, `order`).
  - Criação e edição via `useListCustomFields`, `createCustomField` e `updateCustomField`, com geração automática de chave `snake_case` a partir do rótulo em português, suporte a tipos (`Text`, `Number`, `Date`, `Select`, `Boolean`, `File`), opções separadas por vírgula, obrigatoriedade, visibilidade pública e ordem.
  - Alternância de ativo/oculto respeitando **RN-ORG-03** (desativar oculta o campo sem apagar dados).
- **Tipos de ativo do cliente (`src/app/(app)/configuracoes/tipos-ativo/page.tsx`)**:
  - Exibe os tipos de ativo habilitados na conta (`useListAssetTypes`) com seus campos, obrigatoriedade e indicação de criptografia em campos sensíveis (ex.: senha/padrão de aparelho).
  - Catálogo dos 8 presets (`vehicle`, `motorcycle`, `device`, `pet`, `property`, `equipment`, `dependent`, `generic`) para ativação com 1 clique (`addAssetTypePreset`).
- **Terminologia (`src/app/(app)/configuracoes/terminologia/page.tsx`)**:
  - Edição dos 12 termos (singular e plural) agrupados por área de negócio, sugestões rápidas por nicho (Pet shop, Clínica/Saúde, Oficina, Escola) e botão de restaurar padrão do perfil.
  - Gravação via `updateOrgSettings` preservando as configurações visuais de aparência e atualizando o contexto SSR do `next-intl`.
- **Testes de unidade**: `src/features/settings/organizationConfig.test.ts`.

---

## 3. F1-FE-03 — Painel Inicial por Perfil e Checklist de Ativação (`frontend/apps/backoffice`)

### O que foi feito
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
- **Testes de unidade**: `src/features/dashboard/profileDashboard.test.ts`.
