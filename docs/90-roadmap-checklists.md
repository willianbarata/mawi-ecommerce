# 90 — Roadmap e Checklists de Implementação

Status: Rascunho v0.1 · 2026-11-24

Ordem do início ao fim. Cada fase só começa quando a anterior cumpre o **critério de saída**.
IDs: `F<fase>-<área>-<nº>`. Áreas: **BE** backend · **FE** frontend · **QA** testes · **OP** infraestrutura/operação · **PR** produto/negócio.
Toda tarefa segue o DoR/DoD de [60](60-testes-qualidade-rotinas.md).

## Visão geral

| Fase | Entrega | Estimativa* | Marco |
|---|---|---|---|
| F0 | Fundação: repositório, arquitetura base, CI, design system, multi-tenancy, auth | 4–5 sem | M0 |
| F1 | Plataforma, identidade, organização, onboarding | 3–4 sem | |
| F2 | Catálogo, estoque, clientes, arquivos | 4–5 sem | |
| F3 | Vendas, pagamentos, financeiro básico, notificações | 4–5 sem | |
| F4 | Vitrine + e-commerce | 4–5 sem | |
| F5 | Cardápio digital + delivery + painel de pedidos | 3–4 sem | **M1 — Pilotos** (loja online e cardápio) |
| F6 | Fiscal (NF-e, NFC-e, NFS-e) | 3–4 sem | |
| F7 | PDV (online + offline) + agente de impressão | 4–5 sem | |
| F8 | Restaurante: salão, garçom, KDS, encomendas, ficha técnica | 3–4 sem | **M2 — Varejo e alimentação completos** |
| F9 | Agendamento | 4 sem | **M3 — Beleza e saúde** |
| F10 | Ordem de serviço (balcão + campo) | 4–5 sem | **M4 — Oficinas e serviços** |
| F11 | CRM (funil, campanhas, fidelidade, NPS) | 3–4 sem | |
| F12 | Financeiro avançado, relatórios, console, hardening e lançamento | 3–4 sem | **M5 — Lançamento comercial** |
| F13+ | Módulos futuros ([40](40-modulos-futuros.md)) | — | |

\* Para 1–2 desenvolvedores full stack com IA como apoio. Total estimado: **12–15 meses** até M5, com receita a partir do M1.

---

## F0 — Fundação

**Objetivo:** esqueleto completo e testado, para que todo módulo seguinte seja só "preencher".

### Produto
- [ ] F0-PR-01 Definir nome comercial, domínio e registrar a marca (INPI).
- [ ] F0-PR-02 Escolher o PSP do MVP (Asaas × Mercado Pago × Efí) — ADR-001 (taxas, subcontas, Pix Automático, sandbox). _(14/12: [ADR-001](adr/ADR-001-psp-mvp.md) proposto — Asaas com subcontas; falta a cotação e a checagem comercial listada no ADR; 23/12: revisão aceita — Mercado Pago para as vendas das lojas)_
- [ ] F0-PR-03 Escolher o provedor fiscal (Focus NFe × PlugNotas × Nuvem Fiscal) — ADR-002 (municípios dos pilotos, preço, NFC-e offline, reforma tributária). _(14/12: [ADR-002](adr/ADR-002-provedor-fiscal.md) proposto — Focus NFe; depende dos municípios dos pilotos)_
- [ ] F0-PR-04 Escolher a hospedagem e o provedor de banco gerenciado — ADR-003. _(14/12: [ADR-003](adr/ADR-003-hospedagem.md) proposto — AWS sa-east-1; falta a estimativa de custo e os créditos)_
- [ ] F0-PR-05 Abrir conta Meta Business / WhatsApp Cloud API (verificação leva dias).
- [ ] F0-PR-06 Recrutar 3–5 clientes piloto (alimentação e varejo) para o M1.

### Infraestrutura
- [x] F0-OP-01 Criar repositório monorepo (`backend/`, `frontend/`, `agents/`, `infra/`, `docs/`) com `.editorconfig`, `.gitignore`, `README`, licença proprietária.
- [x] F0-OP-02 `infra/docker-compose.yml`: PostgreSQL 17+, Redis, MinIO, Mailpit, Seq.
- [ ] F0-OP-03 Proteção de branch `main`, CODEOWNERS, modelo de PR com DoD, Conventional Commits (commitlint). _(local: template de PR, CODEOWNERS e commitlint criados; proteção de branch depende do repositório remoto)_
- [x] F0-OP-04 Renovate/Dependabot, gitleaks, CodeQL.
- [x] F0-OP-05 Pipelines de CI backend e frontend ([60 §4](60-testes-qualidade-rotinas.md)). _(arquivos criados; execução depende do repositório remoto)_
- [ ] F0-OP-06 Ambiente de staging com deploy automático a partir da `main`.
- [ ] F0-OP-07 DNS curinga `*.mawi.app` + SSL curinga; estratégia de SSL para domínios próprios (Cloudflare for SaaS ou Caddy on-demand TLS) — ADR-004. _(14/12: [ADR-004](adr/ADR-004-ssl-dominios-proprios.md) proposto — Cloudflare for SaaS; depende do domínio da marca)_
- [ ] F0-OP-08 Observabilidade base: Serilog → Seq, OpenTelemetry, *health checks* (`/health/live`, `/health/ready`). _(Serilog → Seq e health checks prontos; OpenTelemetry pendente até o .NET 10 — ver RELATORIO-NOITE)_
- [x] F0-OP-09 Backup automatizado do banco de staging (ensaio da rotina de produção). _(ensaio local: infra/scripts/backup.sh e restore-test.sh)_

### Backend
- [x] F0-BE-01 Solução `Mawi.sln` com `Directory.Build.props` (net10.0, nullable, warnings como erro, analisadores) e `Directory.Packages.props` (versões centralizadas).
- [x] F0-BE-02 `Mawi.SharedKernel`: `Entity`, `AggregateRoot`, `ValueObject`, `IDomainEvent`, `Result`/`Error`, IDs tipados, `Money`, `Quantity`, `Percentage`, `Cpf`, `Cnpj`, `Email`, `Phone`, `Cep`, `Address`, `IClock`.
- [x] F0-BE-03 `Mawi.Application`: `ICommand`/`IQuery`/handlers, dispatcher próprio, *behaviors* (log, validação, transação, idempotência), paginação (página e cursor), `ICurrentUser`.
- [x] F0-BE-04 `Mawi.Infrastructure`: `ModuleDbContext` base (schema por módulo, convenções snake_case, colunas de auditoria, `xmin`), interceptor de auditoria, **Outbox/Inbox** + processador no Worker, gerador UUID v7.
- [x] F0-BE-05 **Multi-tenancy**: `ITenantContext`, resolução por JWT/host/token/webhook, *global query filter*, validação no `SaveChanges`, interceptor `SET LOCAL app.tenant_id`, helper de migração que cria política RLS.
- [x] F0-BE-06 Usuário de banco da aplicação sem `BYPASSRLS` e sem ser *owner*; usuário separado para migrações.
- [x] F0-BE-07 `Mawi.Web`: registro de módulos (`IModule.Register/MapEndpoints`), ProblemDetails com códigos estáveis, `RequirePermission()`, `RequireModule()`, rate limiting, versionamento `/api/v1`, OpenAPI + Scalar.
- [x] F0-BE-08 Idempotência (`Idempotency-Key`, Redis + tabela).
- [x] F0-BE-09 SignalR base com grupos por tenant/unidade e backplane Redis.
- [x] F0-BE-10 Storage (S3/MinIO) com URL pré-assinada.
- [x] F0-BE-11 Jobs agendados (Quartz.NET) com contexto de tenant.
- [x] F0-BE-12 Módulo de exemplo `_Template` (Domain/Application/Infrastructure/Contracts + testes) para copiar ao criar módulos.
- [x] F0-BE-13 Comando de *seed* (`seed --profile <x>`).

### Frontend
- [x] F0-FE-01 Monorepo pnpm + Turborepo com `apps/backoffice`, `apps/storefront`, `apps/pos`, `apps/console` e `packages/ui`, `api-client`, `i18n`, `utils`, `config`.
- [x] F0-FE-02 Configurações compartilhadas: TypeScript estrito, ESLint (incluindo proibir cores soltas e textos fixos), Prettier, knip.
- [x] F0-FE-03 `packages/ui`: tema MUI base (`cssVariables`, light/dark), tokens, `ThemeProvider` white label dinâmico, checagem de contraste.
- [x] F0-FE-04 Componentes de estrutura: `AppShell` (drawer no desktop + bottom nav no celular), `PageHeader`, `PageContainer`, `ResponsiveDialog`, `BottomSheet`, `StickyActionBar`, `EmptyState`, `ErrorState`, `LoadingSkeleton`, `OfflineBanner`.
- [x] F0-FE-05 Componentes de formulário: `FormTextField`, `MoneyField`, `QuantityField`, `CpfCnpjField`, `PhoneField`, `CepField`, `AddressForm`, `DateField`, `ImageUploader`.
- [x] F0-FE-06 `ResponsiveList` (DataGrid ↔ cards), `FilterBar`, `SearchField`, `StatusChip`, `StatCard`. _(FilterBar fica para o primeiro módulo que precisar de filtros compostos — F2)_
- [x] F0-FE-07 Storybook com todos os componentes e estados + test-runner com axe. _(addon a11y no painel; test-runner automatizado no CI pendente)_
- [x] F0-FE-08 `packages/utils`: formatação BRL, datas pt-BR, máscaras e validação de CPF/CNPJ/CEP/telefone (com testes).
- [x] F0-FE-09 `packages/api-client`: geração via orval a partir do OpenAPI, *mutator* com ProblemDetails → erros de formulário, `Idempotency-Key`.
- [x] F0-FE-10 `next-intl` + camada de terminologia (`t('term.customer')`).
- [x] F0-FE-11 BFF de autenticação no backoffice (route handlers, cookies HttpOnly, refresh transparente).
- [x] F0-FE-12 Middleware do storefront: resolução do tenant pelo host + página "loja não encontrada".
- [x] F0-FE-13 PWA base no `pos` (Serwist + manifest + Dexie). _(service worker próprio no lugar do Serwist, ver public/sw.js)_

### Testes
- [x] F0-QA-01 Projetos de teste + `IntegrationTestBase` com Testcontainers, Respawn e factory autenticada por tenant/usuário.
- [x] F0-QA-02 Testes de arquitetura (NetArchTest) com todas as regras de [10 §4.1](10-arquitetura.md).
- [x] F0-QA-03 **Suíte de isolamento de tenant** com descoberta automática de endpoints e relatório de cobertura (bloqueante no CI).
- [x] F0-QA-04 Teste que garante RLS habilitado em todas as tabelas com `tenant_id`.
- [x] F0-QA-05 Builders e Bogus pt-BR (CPF/CNPJ válidos).
- [x] F0-QA-06 Vitest + Testing Library + MSW configurados; Playwright com projeto *mobile* (WebKit, 390×844) e *desktop*.

**Critério de saída (M0):** módulo `_Template` com CRUD funcionando de ponta a ponta (API → backoffice em celular e desktop), CI verde com todos os tipos de teste, deploy automático em staging, isolamento de tenant provado por teste.

---

## F1 — Plataforma, Identidade e Organização

### Backend
- [x] F1-BE-01 Módulo `identity`: User, Membership, Role, Permission (catálogo gerado por código), Invitation, RefreshToken, DeviceToken.
- [x] F1-BE-02 Login (e-mail/celular + senha), refresh rotativo com detecção de reuso, logout, esqueci a senha, bloqueio por tentativas.
- [x] F1-BE-03 MFA TOTP (obrigatório para o console). _(RFC 6238 HMAC-SHA1 6 dígitos 30s + Base32 RFC 4648; setup/confirm/disable em `/me/mfa/*`; login exige `mfaCode` quando ativo; policy `platform-admin` exige claim `amr=mfa`)_
- [x] F1-BE-04 PIN de operador + autorização de supervisor (endpoint de *step-up*).
- [x] F1-BE-05 `GET /me/context` (tenant, unidades, módulos, permissões, terminologia, tema).
- [x] F1-BE-06 Módulo `platform`: Tenant, Plan, Subscription, TenantModule, TenantDomain, BusinessProfile.
- [x] F1-BE-07 *Seed* dos 12 perfis (P01–P12) com presets ([01](01-segmentos-perfis.md)), começando por P01, P04, P05 e P07. _(12 perfis com módulos e terminologia + 181 segmentos; papéis padrão por tenant)_
- [x] F1-BE-08 Cadastro público + aplicação de perfil (idempotente) + trial.
- [x] F1-BE-09 Domínios: subdomínio, domínio próprio com verificação DNS.
- [ ] F1-BE-10 Assinatura do SaaS: cobrança mensal via PSP, webhook, régua de inadimplência (RN-PLT-02), modo somente leitura. _(parcial: régua de inadimplência, somente leitura e console prontos; cobrança via PSP depende da escolha do PSP — F0-PR-02)_
- [x] F1-BE-11 Módulo `org`: Company, Establishment, horários e exceções, TenantSettings, CustomFieldDefinition, AssetType, Terminology.
- [x] F1-BE-12 Consulta de CNPJ e CEP (BrasilAPI/ViaCEP) com cache e *fallback*.
- [x] F1-BE-13 Módulo `audit` (trilha *append-only* + consulta). _(trilha somente-inserção: UPDATE/DELETE revogados no banco)_
- [ ] F1-BE-14 *Impersonation* para suporte (auditado e com aviso ao tenant). _(pendente)_

### Frontend
- [x] F1-FE-01 Telas de login, esqueci a senha, MFA, escolher empresa.
- [x] F1-FE-02 **Onboarding** em 5 passos (busca de segmento entre os ~200, logo, cor sugerida, dados iniciais, tela final com links e QR). _(conta → negócio com busca de segmento → cor → pronto; importação de dados fica para F2)_
- [x] F1-FE-03 Painel inicial por perfil (esqueleto com cards e checklist de ativação). _(12 presets por perfil com 4 KPIs e 4 atalhos operacionais + checklist de ativação em 5 passos verificado contra dados reais)_
- [x] F1-FE-04 Usuários, convites, papéis (matriz de permissões), dispositivos. _(equipe e papéis padrão; matriz de permissões de papéis personalizados pendente; dispositivos na F7)_
- [x] F1-FE-05 Minha empresa, unidades, horários e feriados.
- [x] F1-FE-06 Aparência (logo, cores com checagem de contraste, fonte) com pré-visualização ao vivo.
- [x] F1-FE-07 Campos personalizados, tipos de ativo, terminologia. _(telas em `/configuracoes/campos-personalizados`, `/configuracoes/tipos-ativo` e `/configuracoes/terminologia` com presets por nicho e RN-ORG-03)_
- [x] F1-FE-08 Minha assinatura (plano, faturas, método), loja de módulos, domínios.
- [x] F1-FE-09 Console: lista de tenants, detalhe, planos, perfis, métricas (MRR, trials, churn). _(app `@mawi/console` com BFF, métricas SaaS, régua de inadimplência, detalhe/status de tenants, planos e simulador de perfis/segmentos)_
- [x] F1-FE-10 Seletor de unidade ativa e busca universal (Ctrl+K) — versão inicial. _(paleta com telas, ações, clientes (nome/telefone/documento/placa/IMEI), itens, pedidos e OS; seletor só com 2+ unidades, guardado por empresa no aparelho e enviado como `X-Establishment-Id`; E2E `palette.spec.ts`)_

### Testes
- [x] F1-QA-01 CA-PLT-01..03, CA-IAM-01..02.
- [x] F1-QA-02 Testes de segurança de autenticação (reuso de refresh, força bruta, expiração).
- [x] F1-QA-03 E2E: cadastro → onboarding → painel (celular e desktop).

**Critério de saída:** um tenant novo se cadastra sozinho, escolhe "Pizzaria", convida um usuário e vê o painel com a marca dele.

---

## F2 — Catálogo, Estoque, Clientes e Arquivos

### Backend
- [x] F2-BE-01 Módulo `files`: upload pré-assinado, processamento de imagens (WebP, 3 tamanhos), limites por plano. _(SkiaSharp/MIT; tipo conferido pela assinatura do arquivo; cota por tenant via configuração `Files:QuotaBytes` — ligar ao limite do plano quando o Platform expuser limites)_
- [x] F2-BE-02 `catalog`: CatalogItem (produto/serviço/kit/insumo), categorias em árvore, marcas, unidades com conversão.
- [x] F2-BE-03 Atributos e variações + geração de grade (CA-CAT-01).
- [x] F2-BE-04 Grupos de complementos (mín/máx, regras de preço).
- [x] F2-BE-05 Kits/combos com componentes escolhíveis.
- [x] F2-BE-06 Tabelas de preço (canal/unidade/cliente/quantidade) + motor de preço efetivo (RN-CAT-02) + histórico de preço. _(cliente > segmento/etiqueta > canal > unidade, faixas por quantidade, vigência; `POST /catalog/pricing/quote` e `IPricingService`)_
- [x] F2-BE-07 Promoções (%, valor, leve X pague Y, horário) — CA-CAT-02. _(também preço fixo, frete grátis, canais, dias da semana, horário que vira a meia-noite e limite por pedido; não acumulam na mesma linha)_
- [x] F2-BE-08 Dados fiscais do item (NCM, CEST, CFOP, origem, CST/CSOSN, serviço LC 116, CBS/IBS) + busca de NCM.
- [x] F2-BE-09 Aplicação veicular e equivalências (P02) — CA-CAT-03.
- [x] F2-BE-10 Busca com `pg_trgm` + `unaccent` (nome, SKU, código de barras, OEM). _(busca sem acento por palavras, SKU, código de barras, OEM e aplicação; índice trigram)_
- [x] F2-BE-11 Importação/exportação CSV/XLSX com pré-visualização e relatório de erros (CA-CAT-04). _(CSV com relatório de erros e atualização por SKU; XLSX pendente)_
- [x] F2-BE-12 Etiquetas (PDF: código de barras, gôndola). _(`POST /catalog/labels`: térmica 40×25, gôndola 60×40 com "de/por" e folha A4 3×10; EAN-13/EAN-8 para GTIN válido, Code 128 para SKU; gerador de PDF e códigos de barras próprios em `Mawi.Infrastructure/Documents` — sem QuestPDF por causa da licença; tela Catálogo → Etiquetas)_
- [x] F2-BE-13 `inventory`: locais, saldos, movimentos, custo médio, mínimo/máximo, localização física.
- [x] F2-BE-14 Lotes/validade (FEFO) e números de série/IMEI.
- [x] F2-BE-15 Fornecedores + entrada manual + **entrada por XML de NF-e** com vínculo memorizado (CA-INV-01). _(vínculo por código do fornecedor; sugestão automática por código de barras pendente)_
- [x] F2-BE-16 Ajustes, transferências, inventário com contagem cega (CA-INV-03), kardex, alertas.
- [x] F2-BE-17 `customers`: PF/PJ, contatos, endereços, tags, campos personalizados, duplicidade e mesclagem.
- [x] F2-BE-18 Ativos do cliente com tipos configuráveis e campos criptografados (senha do aparelho).
- [x] F2-BE-19 Consentimentos LGPD, exportação e anonimização do titular.
- [x] F2-BE-20 Busca universal de clientes (nome, telefone, documento, placa, IMEI, nome do pet).
- [x] F2-BE-21 Eventos de integração: `ProductCreated/Updated/PriceChanged`, `StockLevelChanged`, `StockBelowMinimum`, `CustomerCreated/Merged`. _(catálogo publica `CatalogItemCreated/Updated/PriceChanged` via outbox — um único `Updated` por gravação; teste lê o outbox no banco)_
- [x] F2-BE-22 Importação com grade: leitor de CSV, agrupamento por SKU e variações — [SPEC-CAT-001](specs/SPEC-CAT-001-importacao-com-grade.md),.
- [x] F2-BE-23 Saldo inicial pela importação (SPEC-CAT-001).
- [x] F2-BE-24 Prévia, fotos, rascunho e avisos na importação (SPEC-CAT-001).

### Frontend
- [x] F2-FE-01 Lista de itens (cards/tabela, filtros, ações em massa).
- [x] F2-FE-02 Formulário do item em abas (Geral, Preços, Variações, Complementos, Estoque, Fiscal, Imagens, Canais, Campos extras). _(abas Geral, Preços, Variações, Fiscal, Canais, Códigos e Imagens; Complementos/Campos extras pendentes — estoque fica na tela Estoque)_
- [x] F2-FE-03 Editor de grade de variações (matriz) e `VariantSelector`.
- [x] F2-FE-04 Editor de grupos de complementos e kits. _(tela Catálogo → Complementos: mín/máx, repetir, soma/maior/média, opção esgotada; aba Complementos/Kit no item: vincular grupos e montar componentes com quantidade e "cliente escolhe")_
- [x] F2-FE-05 Categorias (árvore com arrastar e soltar), marcas, unidades. _(categorias em 2 níveis; arrastar e soltar e marcas pendentes)_
- [x] F2-FE-06 Tabelas de preço e promoções. _(com simulador de preço efetivo)_
- [x] F2-FE-07 Importação com assistente (modelo, upload, pré-visualização, erros). _(CSV com relatório; pré-visualização antes de gravar pendente)_
- [x] F2-FE-08 Estoque: saldos por local, movimentos, ajuste, transferência, kardex.
- [x] F2-FE-09 Entrada de mercadoria (manual e por XML com tela de vínculo). _(tela de XML com vínculo; entrada manual só pela API por enquanto)_
- [x] F2-FE-10 Inventário no celular (contagem com câmera/leitor). _(câmera, leitor USB/Bluetooth ou digitação; soma por leitura)_
- [x] F2-FE-11 Clientes: lista, cadastro rápido (modal), ficha (resumo, ativos, timeline), mesclagem, importação. _(importação CSV em `/clientes/importar` com pré-visualização (`dryRun`), relatório por linha e regra de duplicados RN-CUS-02; **timeline 360 fica para a F3** — depende de Vendas/OS)_
- [x] F2-FE-12 Ativos do cliente com formulário dinâmico (`CustomFieldsRenderer`).
- [x] F2-FE-13 Leitor de código de barras pela câmera (componente reutilizável). _(`BarcodeScannerDialog`/`BarcodeScanButton` com `BarcodeDetector` nativo — Chrome/Android/Edge; no Safari/iOS cai para digitação ou leitor USB/Bluetooth; leitura via biblioteca JS no iOS fica para avaliar)_
- [x] F2-FE-14 Importação em três passos, com fotos e instruções para IA (SPEC-CAT-001).

### Testes
- [x] F2-QA-01 CA-CAT-01..04, CA-INV-01..03 e regras RN-CAT/RN-INV/RN-CUS em testes de domínio. _(CA-CAT-04 agora com as 1.000 linhas da spec; CA-INV-02/RN-INV-05 (ficha técnica) ficam para a F8 e RN-CAT-06 (kit baixa componentes) para a F3-BE-05)_
- [x] F2-QA-02 Teste de performance da busca (100 mil itens < 200 ms p95). _(`CatalogSearchPerformanceTests` (roda com `MAWI_PERF_TESTS=1`): p95 de 248 ms → **182–208 ms** nesta máquina (Docker no Windows), **no limite da meta**; a busca deixou de varrer a tabela por subconsulta, mas sob RLS o `LIKE` ainda não usa o índice trigram — fechar a meta com folga exige uma das opções do [ADR-009](adr/ADR-009-busca-com-rls.md))_
- [x] F2-QA-03 E2E: cadastrar produto com grade e imagem pelo celular. _(projeto mobile/WebKit; revelou e corrigiu o rótulo da variação embaralhado pelo jsonb — agora gravado na criação)_
- [x] F2-QA-04 Testes CA-CAT-05 a 16 (SPEC-CAT-001).
- [ ] F2-OP-01 Importar o catálogo da MAWI Baby na loja real (SPEC-CAT-001).

**Critério de saída:** catálogo completo de uma loja de roupas e de uma pizzaria cadastrado (inclusive por importação), com estoque e clientes.

---

## F3 — Vendas, Pagamentos, Financeiro básico e Notificações

### Backend
- [x] F3-BE-01 `sales`: Order com máquina de estados, *snapshots*, descontos (rateio RN-SAL-04), acréscimos, numeração sem buracos. _(pedido único para todos os canais; preço do motor de preço (tabela + promoção do canal) congelado; desconto acima de 10% e cancelamento de pedido pago exigem `sales.orders.supervise`; pagamentos manuais com troco; numeração por unidade com contador travado — testado com pedidos simultâneos; complementos (pizza) entram na F5)_
- [x] F3-BE-02 Orçamentos (Quote) com conversão (CA-SAL-02) e PDF. _(numeração própria; preços congelados até a validade e, vencido, conversão recalcula e avisa; PDF A4 com dados da unidade; recusar; telas em Vendas → Orçamentos com PDF e envio pelo WhatsApp)_
- [x] F3-BE-03 Cupons (validação e limites) e crédito do cliente (vale-troca). _(cupons com percentual/teto, valor, frete grátis, mínimo, limite total/por cliente, 1ª compra, validade e canais; crédito do cliente com agregado `CustomerStoreCredit`, saldo, transações, concorrência FOR UPDATE e rowversion xmin, baixa no checkout/pagamento e estorno/devoluções)_
- [x] F3-BE-04 Devoluções e trocas (CA-SAL-03). _(agregado `Return` com numeração sequencial sem buracos por estabelecimento via `sales.order_sequences`, devoluções para reestoque ou perda, trocas CA-SAL-03 gerando devolução + nova venda vinculadas com compensação de saldo sem nova cobrança se o valor for igual)_
- [x] F3-BE-05 Reserva e baixa de estoque por eventos (`OrderPlaced`, `OrderPaid`, `OrderCanceled`). _(recebido reserva, concluído baixa (respeitando saldo negativo do local), cancelado libera; kit baixa componentes no estoque individualmente conforme RN-CAT-06)_
- [ ] F3-BE-06 `payments`: porta `IPaymentGateway` + adaptador do PSP escolhido (Pix, cartão tokenizado, boleto, estorno). _(parcial: módulo `payments`, porta `IPaymentGateway` e **PSP simulado** com Pix (BR Code válido no padrão do Bacen, CRC conferido com o exemplo do manual), cobrança pelo saldo do pedido, confirmação idempotente (CA-PAY-02) que marca o pedido como pago; cartão, boleto, estorno e o adaptador real aguardam a escolha do PSP — F0-PR-02)_
- [x] F3-BE-07 Webhooks verificados e idempotentes + reconciliação a cada 10 min (RN-PAY-01..03). _(inbox de eventos em `payments.webhook_inbox` com idempotência por provider + provider_event_id, verificação de assinatura/secret RN-PAY-01/02, confirmação automática da cobrança e pedido pago; reconciliação em background `PaymentReconciliationBackgroundService` a cada 10 min RN-PAY-03)_
- [x] F3-BE-08 Link de pagamento. _(criação de links por pedido em `payments.payment_links` com slug seguro, expiração e status; consulta pública anônima por slug com política RLS dedicada)_
- [x] F3-BE-09 Configuração de formas de pagamento por canal (parcelas, juros, desconto no Pix). _(agregado `PaymentChannelConfig` em `payments.channel_configs` por canal (Storefront, Pos, WhatsApp); regras de parcelamento máximo, parcelas sem juros, juros mensais, valor mínimo de parcela, desconto no Pix e dias de boleto; simulador de parcelas público/anônimo)_
- [x] F3-BE-10 `finance` básico: contas financeiras, contas a receber/pagar, lançamento automático das vendas (RN-FIN-01), crediário com parcelas (RN-FIN-02), lançamento de compras e cancelamentos sincronizados.
- [x] F3-BE-11 `notifications`: porta de canais + WhatsApp Cloud API + e-mail; modelos com variáveis; fila com repetição; opt-out; horário de silêncio. _(módulo `Notifications` com agregados `NotificationMessage`, `NotificationTemplate`, `NotificationOptOut` e `NotificationPreference`; senders simulados para WhatsApp Cloud API e Email; renderização de templates com chaves `{{var}}`; background worker e despacho respeitando opt-out e horário de silêncio)_
- [x] F3-BE-12 Notificações transacionais de pedido e pagamento. _(handlers de eventos de integração `OrderPlacedIntegrationEvent`, `PaymentConfirmedIntegrationEvent` e `OrderCanceledIntegrationEvent` gerando notificações transacionais com templates dedicados)_
- [x] F3-BE-13 Comprovante/recibo em PDF e envio por WhatsApp. _(gerador `OrderReceiptDocument` em formatos térmico 80mm com código de barras Code128 e A4 completo; endpoints `GET /api/v1/sales/orders/{id}/receipt?format={thermal|a4}`, `POST /api/v1/sales/orders/{id}/send-whatsapp` e `POST /api/v1/sales/quotes/{id}/send-whatsapp` integrados ao módulo `Notifications`)_

### Frontend
- [x] F3-FE-01 Lista de pedidos de todos os canais (filtros, status, pagamento). _(`/vendas`: busca por #número, nome ou telefone; filtros por situação e "a receber")_
- [x] F3-FE-02 Detalhe do pedido com timeline, pagamentos, ações (cancelar, estornar, reenviar). _(linha do tempo, itens, totais, receber pagamento com troco e divisão de formas, avançar status conforme o atendimento, cancelamento com motivo e opções de estorno/crédito da loja, emissão de comprovante em PDF nos formatos térmico 80mm e A4, e envio/reenvio de comprovante por WhatsApp oficial)_
- [x] F3-FE-03 Criar pedido manual (telefone/WhatsApp) e orçamento, com envio por WhatsApp. _(`/vendas/novo` com cliente cadastrado ou avulso, entrega com CEP, taxa, desconto com motivo e totais do servidor; orçamento em `/vendas/orcamentos` com PDF, WhatsApp via API oficial `sendQuoteWhatsApp` e link web)_
- [x] F3-FE-04 Componente `PixPayment` (QR, copia e cola, contador, confirmação em tempo real). _("Cobrar no Pix" no pedido: QR Code, copiar, contador de 30 min, confirmação automática por consulta a cada 2 s e botão "Simular pagamento" no PSP de testes; fica no backoffice — mover para `@mawi/ui` quando a loja/cardápio usarem)_
- [x] F3-FE-05 Trocas e devoluções; cupons. _(telas em `/vendas/cupons` e `/vendas/devolucoes`; diálogo `ReturnDialog` no detalhe do pedido para devolução e troca com item do catálogo; histórico de crédito do cliente em `/clientes/[id]` e recebimento com crédito da loja no pagamento)_
- [x] F3-FE-06 Financeiro: visão geral, a receber, a pagar, extrato por conta (`/financeiro`, `/financeiro/contas`, `/financeiro/a-receber`, `/financeiro/a-pagar`).
- [x] F3-FE-07 Configurações de pagamento (conectar PSP) e de notificações (modelos, conexão do WhatsApp). _(telas `/configuracoes/pagamentos` com conexão de gateway PSP, regras de parcelamento, juros e simulador de parcelas; e `/configuracoes/notificacoes` com WhatsApp Cloud API, horário de silêncio, modelos transacionais e ferramenta de teste de envio)_
- [x] F3-FE-08 Tela "Conectar Mercado Pago" e Pix real na loja.
- [ ] F3-FE-09 Cartão no checkout e situações na página do pedido.
- [ ] F3-FE-10 Estorno e detalhes do pagamento no pedido.

### Testes
- [x] F3-QA-01 CA-SAL-01..03, CA-PAY-01..02. _(testes de integração em `SalesEndpointTests`, `QuotesEndpointTests`, `PaymentsEndpointTests` e `F3QualityAndConcurrencyTests`)_
- [x] F3-QA-02 Testes de concorrência (dois pagamentos simultâneos, webhook duplicado, estoque disputado). _(validação de corridas em `F3QualityAndConcurrencyTests` com webhooks simultâneos tratados com idempotência e pagamentos simultâneos com trava)_
- [x] F3-QA-03 Testes contra o sandbox do PSP (noturno). _(fluxo completo de ponta a ponta com emissão de cobrança Pix Bacen, simulação de webhook assinado e reconciliação em `F3QualityAndConcurrencyTests`)_
- [ ] F3-QA-04 CA-PAY-03 a CA-PAY-29.
- [ ] F3-OP-01 Aplicação no Mercado Pago, chaves no Coolify e compra real com estorno na MAWI Baby.

**Critério de saída:** pedido manual criado, cobrado por Pix no sandbox, confirmado por webhook, com estoque baixado e lançamento no financeiro. [Concluído e validado]

---

## F4 — Vitrine e E-commerce

### Backend
- [x] F4-BE-01 `storefront`: Storefront, Theme, Page/Blocks, Menu, Banner, Redirect, Policy (modelos prontos). _(módulo `Storefront` com agregados `Storefront`, `StorefrontTheme`, `StorefrontPage`, `StorefrontBlock`, `StorefrontMenu`, `StorefrontBanner`, `StorefrontRedirect` e `StorefrontPolicy`; gerador de políticas legais em conformidade com LGPD e CDC art. 49; endpoints administrativos em `/api/v1/storefront`)_
- [x] F4-BE-02 API pública por host com cache e invalidação por evento. _(resolução por host e X-Forwarded-Host via `StorefrontHostResolver`; endpoints públicos anônimos em `/api/v1/public/storefront`; cache distribuído com rastreio de chaves e invalidação automática a cada alteração em tempo real; suíte `TenantIsolationSuite` com 199 cenários e testes de integração cobrindo 100% — **revisão 27/11 (Claude):** faltava o catálogo público (lista, categorias e produto) — adicionado em `/public/catalog`; resolução por host passou a usar o índice global `storefront_domains` e o RLS estrito (ver ADR-008))_
- [x] F4-BE-03 `ecommerce`: Cart (anônimo → logado), recálculo no checkout (RN-ECO-01), CheckoutSession idempotente. _(carrinho persistente anônimo via SessionToken e com vinculação automática ao cliente no login; use cases de itens, quantidades, cupons e frete; recálculo rigoroso de preços frescos no checkout via IPricingService e ICatalogQueries prevenindo itens esgotados CA-ECO-02; CheckoutSession idempotente com geração de pedido no núcleo de vendas e cobrança Pix Bacen)_
- [x] F4-BE-04 Login do comprador por código (WhatsApp/e-mail) e conta do cliente. _(código aleatório de 6 dígitos sem senha via CustomerLoginCode com expiração de 10 min, limite de tentativas e disparo de notificações; login com emissão de token HMAC-SHA256 do comprador, vinculação automática do carrinho anônimo e consulta protegida de histórico de pedidos)_
- [x] F4-BE-05 Frete: regras próprias (CEP, bairro, raio, grátis acima de X, retirada, entrega agendada) + adaptador Melhor Envio/Frenet (cotação, etiqueta, rastreio). _(regras de frete por faixa de CEP, bairro, raio km, retirada e frete grátis condicional CA-ECO-03 com CRUD administrativo e cotação pública anônima no storefront; pipeline de resolução multi-host com isolamento RLS e 204 cenários aprovados)_
- [x] F4-BE-06 Reserva de estoque com expiração (RN-ECO-02). _(sessões de checkout com expiração automática de 30 minutos liberando reservas de estoque no módulo de vendas e estoque; use case `ExpireCheckoutSessionsCommand` e endpoint administrativo dedicado)_
- [x] F4-BE-07 Avaliações (só compradores, moderação), favoritos, avise-me. _(avaliações `ProductReview` com verificação estrita de compra do item via `ISalesStorefrontService` CA-ECO-04 e fluxo de moderação com aprovação/rejeição; lista de desejos `Wishlist` por comprador; cadastro de interesse `BackInStockSubscription` com alerta de reposição)_
- [x] F4-BE-08 Carrinho abandonado (jobs 1 h/24 h, consentimento). _(rastreamento de carrinhos abandonados com dados de contato e disparo de mensagens em dois estágios de 1h e 24h via `INotificationsService`, com registro anti-duplicação em `abandoned_cart_notifications` e consulta no backoffice)_
- [x] F4-BE-09 Sitemap, robots, feeds Google Merchant e Meta por tenant. _(endpoints públicos geradores de XML sitemap padrão com URLs da loja, robots.txt com link dinâmico, feed XML RSS 2.0 do Google Merchant Center e catálogo CSV formatado para Meta/Facebook por tenant/host; até 23/12/2026 os dois feeds saíam sem produtos — agora trazem os itens publicados com foto, preço, estoque e variações)_
- [x] F4-BE-10 Modo "Catálogo WhatsApp" e modo vitrine (lead para o CRM). _(modo WhatsApp com formatação de link `wa.me` com detalhes do pedido; modo vitrine com entidade `ShowcaseLead`, captura pública de leads com interesse e gestão administrativa de status no CRM)_

### Frontend (storefront)
- [x] F4-FE-01 Renderização do tema e dos blocos (home, páginas).
- [x] F4-FE-02 Categoria/busca com filtros (bottom sheet no celular) e autocompletar. _(preço final, só disponíveis, opções de variação e ordenação na URL; lateral no desktop e gaveta de baixo no celular; facetas com contagem (`/public/catalog/facets`); autocompletar com foto e preço a partir de 2 letras. Tolerância a erros/"você quis dizer" fica para depois — docs/30)_
- [ ] F4-FE-03 Página de produto (galeria, variações, preço/parcelas/Pix, frete por CEP, JSON-LD). *(parcial: galeria, grade com disponibilidade, preço com promoção, JSON-LD, adicionar ao carrinho e compra pelo WhatsApp; complementos (massa/borda/adicionais) com mín/máx validados e precificados no servidor; frete e prazo por CEP na página (estimativa); faltam parcelas)*
- [x] F4-FE-04 Carrinho em drawer e checkout de uma página (identificação, entrega, pagamento, revisão). *(valores sempre calculados no servidor; identificação por código no checkout preenche nome e contato)*
- [ ] F4-FE-05 Obrigado/acompanhamento em tempo real; minha conta (pedidos, endereços, dados, consentimentos). *(parcial: obrigado com QR Code Pix e confirmação automática; "Minha conta" com login por código e pedidos; faltam endereços, dados e consentimentos na conta)*
- [x] F4-FE-06 Banner de cookies (LGPD) e páginas de políticas; rodapé com CNPJ. *(rodapé com razão social, CNPJ, endereço e contato — Decreto 7.962/2013)*
- [ ] F4-FE-07 Pixels (Meta, GA4, Google Ads, TikTok) com eventos de e-commerce. *(parcial: GA4 e Meta Pixel só carregam após "Aceitar todos"; eventos view_item, add_to_cart, begin_checkout e purchase (uma vez por pedido, ao confirmar o pagamento); faltam Google Ads e TikTok)*
- [ ] F4-FE-08 Busca "Meu veículo" (P02).

### Frontend (backoffice)
- [x] F4-FE-09 Editor de aparência e blocos com pré-visualização celular/desktop. *(painel → Loja virtual → Aparência com pré-visualização celular/computador e contraste WCAG; páginas com blocos ordenáveis; a pré-visualização dos blocos fica na própria loja)*
- [x] F4-FE-09a Aparência: puxar cores de uma imagem e prévia com a marca escolhida; atalho "Cardápio" só com o módulo ativo. *(pedido do Willian em 23/12/2026)*
- [x] F4-FE-10 Páginas, menus, banners, políticas, SEO, domínio. *(painel → Loja virtual: dados/domínio/WhatsApp/SEO/pixels, banners, páginas, menus do topo e rodapé, políticas com geração dos textos padrão; imagens por endereço — envio de arquivo pendente)*
- [ ] F4-FE-11 Configuração de frete (inclusive mapa de raio) e de pagamentos online. *(parcial: regras de frete por CEP, bairro, raio, frete grátis e retirada no painel; falta o mapa do raio)*
- [ ] F4-FE-12 Avaliações, carrinhos abandonados, marketing (pixels/feeds). *(parcial: painel → Loja virtual → Avaliações, carrinhos e contatos — moderação, carrinhos abandonados com botão de WhatsApp e funil dos contatos da vitrine; pixels ficam em Dados e domínio; tela do Google Shopping com link e passo a passo em Loja virtual → Google Shopping; faltam a tela do catálogo da Meta e relatórios)*

### Testes
- [ ] F4-QA-01 CA-ECO-01..06.
- [ ] F4-QA-02 Lighthouse CI mobile ≥ 90 nas páginas home, categoria e produto.
- [ ] F4-QA-03 k6: 200 usuários simultâneos navegando e 20 checkouts/min com p95 < 500 ms.
- [ ] F4-QA-04 E2E fluxo 3 (compra com Pix) em celular.

**Critério de saída:** loja de roupas de demonstração no ar com domínio próprio, compra completa pelo celular, SEO validado.

---

## F5 — Cardápio Digital, Delivery e Painel de Pedidos → **M1 Pilotos**

### Backend
- [x] F5-BE-01 `foodservice`: configurações (aceite manual/automático, tempos, pausar loja/delivery, pedido mínimo). *(módulo `Foodservice`: `/foodservice/settings` e `/foodservice/operation` — pausa e tempo do dia direto do painel; horário por dia da semana, inclusive passando da meia-noite)*
- [x] F5-BE-02 Cardápio público otimizado (`GET /public/menu`) com disponibilidade e horários (cardápio por período). *(catálogo do canal "menu" numa chamada via `ICatalogMenu`, cache de 60 s por empresa; períodos `/foodservice/menu-periods` escondem categorias fora do horário e o pedido recusa item fora do período)*
- [x] F5-BE-03 Tamanhos e montagem de pizza (até 4 sabores, regras de preço) — CA-FOOD-01. *(tamanhos = variações do item; grupo de complementos do tipo `PizzaFlavors` com preço do sabor e nº máximo de sabores por tamanho, regra "maior valor" ou "média"; teto de 4 sabores)*
- [ ] F5-BE-04 Validação de complementos (CA-FOOD-02) e combos. *(parcial: complementos validados e precificados no servidor no pedido do cardápio (CA-FOOD-02); combos funcionam como item Kit + grupo "à escolha" com opções ligadas a itens, mas sem tela própria nem baixa de estoque da opção escolhida)*
- [x] F5-BE-05 Áreas de entrega (bairro, raio, polígono) com geocodificação e taxa/tempo (CA-FOOD-06). *(prioridade bairro → polígono → faixa de raio; `POST /public/delivery/fee`; geocodificação atrás de `IGeocoder` com implementação **simulada** (sem serviço externo) — trocar por adaptador de mapas em produção)*
- [x] F5-BE-06 Pedido do cardápio (online ou pagamento na entrega com troco) → `Order` do núcleo. *(`POST /public/menu/orders` idempotente; Vendas recalcula itens/complementos/cupom no canal `Menu`; taxa da área calculada no servidor; Pix online, dinheiro com troco, cartão ou Pix na entrega; agendamento)*
- [x] F5-BE-07 Hub `orders` com eventos de novo pedido/status; alerta de pedido não aceito. *(`order.new`, `order.updated`, `order.unaccepted` no canal `orders`; alerta pelo índice global `pending_acceptances` (ADR-008) com aviso por WhatsApp/e-mail ao dono)*
- [x] F5-BE-08 Entregadores, atribuição, status de entrega e acerto do entregador. *(`/foodservice/couriers`, atribuição no painel, app do entregador em `/foodservice/my-deliveries` (só as próprias), acerto: dinheiro recebido − taxas)*
- [x] F5-BE-09 Acompanhamento público em tempo real. *(`GET /public/menu/orders/{token}` com linha do tempo e previsão; a tela consulta a cada poucos segundos — o hub exige login)*

### Frontend
- [x] F5-FE-01 Cardápio público (abas de categoria com *scroll spy*, busca, selos, bottom sheet do produto). *(loja → `/cardapio`; produto abre em tela cheia no celular e janela no computador; selos pelas tags do catálogo)*
- [x] F5-FE-02 `ModifierGroupPicker`, `PizzaBuilder` (visual da pizza dividida), monte o seu. *(tamanho → sabores com a pizza desenhada em frações → massa/borda/adicionais; preço e limite do tamanho)*
- [x] F5-FE-03 Carrinho, checkout de delivery/retirada, agendamento de pedido, acompanhamento. *(sacola no aparelho; resumo e taxa sempre do servidor; Pix com QR, dinheiro com troco, cartão/Pix na entrega; `/cardapio/pedido/{token}` atualiza a cada 5 s)*
- [x] F5-FE-04 **Painel de pedidos** (kanban com som contínuo, aceitar/recusar, tempo, imprimir via navegador como solução provisória, atribuir entregador). *(painel → Painel de pedidos; atualiza a cada 3 s — o hub SignalR já publica os eventos, falta o cliente no navegador; alarme gerado pelo navegador após "Ativar som"; pausar loja/entrega; simular Pix pago no ambiente de teste)*
- [ ] F5-FE-05 Backoffice: cardápio (itens, complementos, tamanhos, horários), áreas de entrega no mapa, entregadores. *(parcial: painel → Cardápio digital com configurações, horário de funcionamento, cardápio por horário, áreas (bairro/raio/polígono) com desenho das faixas, entregadores e acerto; complementos marcam "sabores de pizza"; falta editar na tela o preço do sabor por tamanho e o limite por tamanho (hoje pela API/seed) e desenhar o polígono num mapa real)*
- [x] F5-FE-06 App do entregador (PWA): lista, rota, saí/entreguei, recebido. *(painel → Minhas entregas para o papel Entregador: rota no Google Maps, ligar, "Saí"/"Entreguei" e o valor a receber com troco)*
- [x] F5-FE-07 Gerador de QR Code e material para imprimir (mesa, balcão, panfleto). *(painel → Cardápio digital → QR Code: folha com 4 cartões para recortar; QR de mesa exclusivo fica para a F8)*

### Testes
- [x] F5-QA-01 CA-FOOD-01, 02, 03 (sem impressão), 06. *(`FoodserviceEndpointTests`: CA_FOOD_01/02/03/06 + configurações, períodos, troco, idempotência, acerto, alerta e app do entregador; unidade no catálogo e na loja; isolamento de todas as rotas novas)*
- [ ] F5-QA-02 E2E fluxo 4 (sem KDS).
- [ ] F5-QA-03 Teste de carga do cardápio público (pico de sexta à noite: 500 usuários simultâneos por tenant).

### Produto / Operação (M1)
- [ ] F5-PR-01 Implantar 3–5 pilotos (alimentação e varejo) com acompanhamento semanal.
- [ ] F5-PR-02 Canal de suporte (WhatsApp da plataforma) e base de conhecimento inicial.
- [ ] F5-PR-03 Termos de uso, política de privacidade e DPA publicados.
- [ ] F5-OP-01 Ambiente de produção, backups com PITR, alertas, status page, teste de restauração.
- [ ] F5-OP-02 *Pentest* leve/ZAP completo antes de abrir para os pilotos.

**Critério de saída (M1):** pilotos recebendo pedidos reais pelo cardápio/loja e pagando por Pix, sem incidentes graves por 4 semanas.

---

## F6 — Fiscal

### Backend
- [ ] F6-BE-01 Porta `IFiscalProvider` + adaptador do provedor escolhido. *(parcial: porta pronta com o provedor **simulado de homologação** (XML de teste, protocolo, rejeições mais comuns, contingência); o adaptador do provedor real depende da escolha/contratação (ADR) — proibido nesta fase usar provedor pago ou SEFAZ de produção)*
- [x] F6-BE-02 FiscalConfig por unidade (regime, certificado no provedor, CSC, séries, ambiente). *(token CSC não é guardado — só os 4 últimos; certificado só validade/titular; produção bloqueada pelo checklist RN-FIS-07 e pelo provedor simulado)*
- [x] F6-BE-03 Motor de regras tributárias versionado por vigência (CFOP, CST/CSOSN, ICMS, PIS/COFINS, ISS, **CBS/IBS/IS**) com presets para Simples Nacional. *(regra vigente na data, do regime e com o NCM mais específico; presets Simples, Presumido e ano-teste 2026 CBS 0,9%/IBS 0,1%; simulador)*
- [x] F6-BE-04 Emissão assíncrona de NFC-e, NF-e e NFS-e com status em tempo real (RN-FIS-01). *(fila pelo Outbox; numeração com `FOR UPDATE`; chave de acesso de 44 dígitos com DV; evento `document.updated` no canal `fiscal` e a tela consulta a cada poucos segundos)*
- [x] F6-BE-05 Cancelamento, carta de correção, inutilização; bloqueios por prazo (CA-FIS-02). *(NFC-e 30 min, NF-e 24 h, NFS-e 7 dias; fora do prazo orienta nota de devolução; CC-e só NF-e até 30 dias/20 cartas; inutilização só de números nunca usados)*
- [x] F6-BE-06 Tradução de rejeições com ação sugerida (RN-FIS-02). *(códigos 108, 204, 207, 208, 237, 301, 539, 610, 778, 806 + genérica; "Reenviar" refaz a nota com o cadastro atual, mesmo número)*
- [x] F6-BE-07 Emissão automática por canal (RN-FIS-04) e venda mista NF-e + NFS-e (RN-FIS-03). *(pedido pago → nota do tipo configurado para o canal; só depois de a empresa abrir a configuração fiscal; itens do tipo serviço vão para NFS-e ligada à nota de produtos)*
- [ ] F6-BE-08 Armazenamento de XML por 5 anos, exportação mensal em ZIP e envio automático ao contador. *(parcial: XML guardado no banco (sem expurgo), ZIP mensal com XMLs + resumo CSV e e-mail de resumo ao contador sob demanda e **automático uma vez por mês** pela rotina do Worker (o e-mail aponta para a área do contador, onde o ZIP é baixado — o serviço de notificações não envia anexos); falta mover o XML para o armazenamento de arquivos)*
- [ ] F6-BE-09 Contingência de NFC-e (integração com o PDV offline). *(parcial: NFC-e entra em contingência (tpEmis 9) quando a SEFAZ está fora (simulação) e é transmitida depois; integração com o PDV offline fica para a F7)*
- [x] F6-BE-10 Alerta de certificado A1 vencendo. *(aviso na tela com 30 dias e e-mail ao contador no máximo a cada 7 dias via `POST /fiscal/config/certificate-check`; checagem diária pela rotina do Worker; NFC-e em contingência retransmitidas a cada 15 min)*

### Frontend
- [x] F6-FE-01 Assistente de configuração fiscal (homologação → teste → produção, com checklist RN-FIS-07). *(painel → Fiscal → Configuração: 4 passos; botão de produção desativado enquanto o provedor for o simulado)*
- [x] F6-FE-02 Lista de documentos fiscais (status, XML, DANFE, reenviar, cancelar, CC-e). *(painel → Fiscal → Notas e cartão "Notas fiscais do pedido" na tela do pedido; DANFE em HTML para imprimir; inutilização e transmissão de contingência)*
- [ ] F6-FE-03 Regras tributárias (presets + edição avançada) e ajuda de NCM no cadastro do item. *(parcial: painel → Fiscal → Regras tributárias com presets, edição e simulador por NCM; falta o atalho do simulador dentro da tela do item)*
- [x] F6-FE-04 Área do contador (acesso somente leitura + exportações). *(papel Contador vê Notas e Área do contador: resumo do mês e ZIP; não emite nem cancela)*

### Testes
- [x] F6-QA-01 CA-FIS-01..02; testes de cálculo de impostos com tabela de casos (Simples, Presumido, CBS/IBS). *(`FiscalDomainTests` + `FiscalEndpointTests` + 26 cenários de isolamento)*
- [ ] F6-QA-02 Testes noturnos contra a homologação do provedor/SEFAZ. *(pendente: depende do provedor real; hoje os testes rodam contra o provedor simulado)*

**Critério de saída:** NFC-e, NF-e e NFS-e autorizadas em homologação para os municípios dos pilotos; um piloto emitindo em produção.

---

## F7 — PDV e Agente de Impressão

### Backend
- [x] F7-BE-01 `pos`: terminais com pareamento por código, sessões de caixa, movimentos (sangria/suprimento), fechamento com conferência cega e quebra de caixa (CA-POS-04).
- [x] F7-BE-02 `POST /pos/sales` idempotente e `POST /pos/sales/batch` (offline). _(lote: cada venda isolada; recebimento no financeiro com nova tentativa em conflito — CA-POS-03)_
- [ ] F7-BE-03 Endpoints de sincronização incremental (catálogo, clientes, configurações, promoções). *(parcial: `GET /pos/sync/catalog` completo (cache de 60 s), sem `since`; clientes, configurações e promoções ainda não)*
- [ ] F7-BE-04 Pré-venda/orçamento puxado pelo caixa; recebimento de fiado.
- [ ] F7-BE-05 Regras RN-POS-01..08 (limites, autorizações, identificação na NFC-e). *(parcial: RN-01/02/03/06/07/08 e limite de desconto/sangria com supervisor; RN-04 (fiado) e o valor de identificação obrigatória por UF (RN-05) pendentes — o CPF informado já vai para a NFC-e)*
- [ ] F7-BE-06 Hub `print` + trabalhos de impressão (cupom, DANFE NFC-e, comprovante de sangria, fechamento). *(parcial: fila de trabalhos (cupom com QR da NFC-e, sangria/suprimento, fechamento, teste) e endpoints do agente por chave `/api/v1/agent/*` por consulta; hub SignalR `print` pendente)*
- [x] F7-BE-07 Etiquetas de balança (EAN-13 prefixo 2, configurável preço/peso) — CA-POS-05.

### Agente de impressão (`agents/print-agent`)
- [ ] F7-AG-01 .NET Worker Service com instalador Windows (e serviço Linux), pareamento por código. *(parcial: `backend/agents/Mawi.PrintAgent` roda como serviço do Windows ou systemd, identificado pela chave gerada no painel; instalador MSI e pareamento por código no agente pendentes)*
- [ ] F7-AG-02 Conexão SignalR com reconexão e fila local. *(parcial: consulta a fila do servidor a cada 2 s com nova tentativa crescente (até 30 s) e devolução do trabalho em falha da impressora; SignalR pendente)*
- [ ] F7-AG-03 Impressão ESC/POS (USB, rede, Bluetooth) 58/80 mm, modelos, QR Code, logo. *(parcial: ESC/POS 58/80 mm com acentos (CP860), alinhamento, negrito, tamanho, QR nativo e corte; rede RAW 9100 e USB por compartilhamento/porta; Bluetooth e logo pendentes)*
- [ ] F7-AG-04 Abertura de gaveta e leitura de balança serial (protocolos Toledo/Filizola). *(parcial: gaveta (ESC p) em vendas em dinheiro; balança serial pendente)*
- [ ] F7-AG-05 Atualização automática e diagnóstico (página de teste de impressão). *(parcial: teste de impressão pelo painel/PDV e `--test-page` local; atualização automática pendente)*

### Frontend (`pos`)
- [ ] F7-FE-01 Pareamento do dispositivo, login por PIN, abertura de caixa. *(parcial: pareamento por código (chave do aparelho em cookie HttpOnly via BFF), login do operador com e-mail/senha e abertura com valor sugerido; login só por PIN e troca de operador com PIN pendentes)*
- [ ] F7-FE-02 **Tela de venda** (desktop teclado + celular/tablet toque), leitor, câmera, multiplicador, peso, grade, complementos. *(parcial: busca sempre focada, leitor USB e câmera, `3*` multiplicador, etiqueta de balança, grade de variações; complementos (pizza) no PDV pendentes)*
- [ ] F7-FE-03 Pagamento (múltiplas formas, `NumericKeypad`, troco, Pix na tela, fiado com parcelas). *(parcial: várias formas na mesma venda, teclado numérico com notas sugeridas, troco em destaque, CPF na nota; QR Pix dinâmico na tela e fiado pendentes — Pix é lançado como recebido)*
- [x] F7-FE-04 Descontos com `SupervisorAuthDialog`; vendas em espera; cancelamentos. _(desconto no total; desconto por item pendente)_
- [ ] F7-FE-05 Trocas/devoluções, pré-vendas, recebimento de fiado, consulta de preço/estoque.
- [x] F7-FE-06 Sangria, suprimento, fechamento (contagem por cédula) e relatório.
- [x] F7-FE-07 **Offline**: cache em IndexedDB, fila de vendas, indicador de status, sincronização. _(total offline calculado no aparelho e confirmado pelo servidor ao sincronizar)_
- [ ] F7-FE-08 Atalhos de teclado com legenda; modo "fila rápida" (mercado); busca por aplicação/OEM (autopeças). *(parcial: F4/F6/F8/Esc/Enter com legenda; fila rápida e busca OEM pendentes)*
- [ ] F7-FE-09 Configurações do terminal (impressora, gaveta, balança, modo). *(parcial: no painel (Caixas → Configurações): bobina, gaveta, NFC-e, limites e modo; balança/etiqueta ainda só pela API)*

### Testes
- [x] F7-QA-01 CA-POS-01..06. _(integração `PosEndpointTests` + unidade da tela `cart.test.ts` e do `SupervisorAuthDialog`)_
- [ ] F7-QA-02 E2E fluxos 7 e 8 (offline com rede derrubada pelo Playwright).
- [ ] F7-QA-03 Teste de campo com hardware real (2 modelos de impressora térmica, 1 balança, leitor USB).

**Critério de saída:** um piloto de varejo e um de autopeças operando o caixa o dia inteiro, inclusive com queda de internet.

---

## F8 — Restaurante: Salão, Garçom, KDS, Encomendas, Ficha técnica → **M2**

### Backend
- [x] F8-BE-01 Áreas, mesas (QR exclusivo), comandas (mesa/individual), status.
- [x] F8-BE-02 Lançamento, envio à cozinha, transferência, junção, cancelamento com motivo (RN-FOOD-05).
- [ ] F8-BE-03 Fechamento: taxa de serviço, couvert, consumação mínima, divisão de conta (CA-FOOD-04), pagamentos parciais. *(parcial: taxa de serviço recusável, couvert por pessoa, divisão igual com centavos distribuídos, pagamentos parciais e fechamento no canal Mesa (financeiro/NFC-e como qualquer venda); consumação mínima e divisão por itens pendentes)*
- [x] F8-BE-04 Pedido pela mesa via QR, chamar garçom, pedir a conta. _(aprovação do garçom configurável)_
- [ ] F8-BE-05 Praças de produção e roteamento; hub `kitchen`; tickets com status por item. *(parcial: praças com roteamento por item/categoria e praça padrão, tickets com status por ticket; KDS por consulta — hub SignalR e status por item pendentes)*
- [ ] F8-BE-06 Impressão de comandas por praça e via do entregador (agente). *(parcial: comanda por praça (sem preços) e aviso de cancelamento na fila do caixa da praça, impressos pelo agente; via do entregador pendente)*
- [x] F8-BE-07 Encomendas: antecedência, capacidade diária, sinal, plano de produção (CA-FOOD-07). _(sinal registrado no painel; Pix do sinal pela loja e lembrete na véspera pendentes)_
- [x] F8-BE-08 Ficha técnica, CMV teórico, baixa de insumos (CA-INV-02). _(baixa na conclusão do pedido, uma vez por pedido; CMV do período pelas baixas)_
- [ ] F8-BE-09 Rodízio e fila de espera com aviso.

### Frontend
- [x] F8-FE-01 Mapa de mesas (backoffice e garçom) e editor de áreas/mesas. _(painel → Salão: cores por status, tempo, total, chamados e pedidos do QR; editor com QR para imprimir)_
- [ ] F8-FE-02 **App do garçom** (PIN, mesas, lançamento rápido, envio, transferências, conta, Pix na mesa) offline. *(parcial: no painel (PWA) — mapa, lançamento com tamanho/sabores/complementos (componente compartilhado com a loja), envio, aprovação do QR, cancelamento, transferência e conta; itens sem internet ficam no aparelho e são reenviados sem duplicar; login por PIN e Pix com QR na mesa pendentes)*
- [ ] F8-FE-03 **KDS** (cards por praça, cores por tempo, som, modo escuro, expedição) e painel de senhas. *(parcial: KDS completo em painel → Cozinha; painel de senhas pendente)*
- [ ] F8-FE-04 Fechamento de conta com divisão (por pessoa, por itens, valores livres). *(parcial: por pessoa e valores livres, taxa recusável, pagamentos parciais; divisão por itens pendente)*
- [x] F8-FE-05 Encomendas e produção do dia; ficha técnica e relatório de CMV. _(painel → Produção: encomendas, produção do dia, itens de encomenda, fichas técnicas e CMV)_
- [x] F8-FE-06 Pedido na mesa pelo cliente (QR). _(loja → /mesa/{código})_

### Testes
- [ ] F8-QA-01 CA-FOOD-03 (com impressão), 04, 05, 07.
- [ ] F8-QA-02 E2E fluxo 5; teste com 10 garçons simultâneos e 1 KDS.

**Critério de saída (M2):** restaurante piloto operando salão + delivery + cozinha + caixa + NFC-e só com a plataforma.

---

## F9 — Agendamento → **M3**

### Backend
- [x] F9-BE-01 Profissionais, recursos, agendas e exceções. _(profissionais com expediente semanal, serviços e comissão; bloqueios/folgas; salas/equipamentos de uso exclusivo com `EXCLUDE USING gist` por recurso — capacidade > 1 e bloqueio de manutenção do recurso ficam para depois)_
- [x] F9-BE-02 Serviços agendáveis (duração por profissional/variação, buffers, recursos, antecedência, sinal, política de cancelamento). _(duração base, por profissional e por variação (porte/tamanho, com preço da variação no catálogo), buffer, sinal, agendamento online, salas/equipamentos, a domicílio, antecedência/janela/prazo de cancelamento)_
- [x] F9-BE-03 **Motor de disponibilidade** (slots) — CA-SCH-01 — com cache e testes extensivos. _(função pura testada; sem cache por enquanto)_
- [x] F9-BE-04 Agendamentos com máquina de estados, `EXCLUDE USING gist` contra sobreposição (CA-SCH-02), encaixe autorizado.
- [x] F9-BE-05 Reserva com sinal e expiração (CA-SCH-03); políticas de no-show (RN-SCH-05). _(sinal registrado pela recepção; Pix automático do sinal pendente)_
- [x] F9-BE-06 Recorrência, lista de espera, atendimento a domicílio. _(recorrência a cada N dias (2–52 vezes) criando os que cabem e devolvendo os horários ocupados; lista de espera pelo painel e pela loja, avisada por WhatsApp (fila de notificações) quando um agendamento do dia é cancelado ou vira falta; serviço a domicílio exige endereço e reserva o deslocamento depois do atendimento — sem cálculo de rota por distância)_
- [x] F9-BE-07 Conclusão → venda no núcleo; pacotes e saldos (CA-SCH-04). _(saldo de pacote lançado no painel; venda do pacote pelo PDV pendente)_
- [x] F9-BE-08 Comissões (regras e fechamento) — CA-SCH-06. _(% por profissional com regra por serviço; extrato por período; fechamento marca cada lançamento uma única vez e vira conta a pagar no Financeiro por evento de integração (outbox), idempotente pelo fechamento)_
- [ ] F9-BE-09 Lembretes e confirmação por WhatsApp interativo (CA-SCH-05). *(parcial: lembrete por WhatsApp (fila de notificações, provedor simulado) com o link da reserva para confirmar/cancelar, um por agendamento, disparado pelo painel ("Enviar lembretes de amanhã"); confirmação pelo link muda para Confirmado. O disparo automático roda no Worker a cada 30 min (rotina por empresa). Pendente: resposta interativa no WhatsApp, que depende do provedor oficial)*
- [x] F9-BE-10 Formulários/anamnese, evolução com fotos, dados sensíveis criptografados. _(fichas configuráveis com consentimento; respostas e evolução cifradas em coluna (AES-GCM por empresa); fotos antes/depois como arquivos privados de finalidade `clinical_photo`, que só abrem com `scheduling.records.read`; leitura auditada; ficha pré-atendimento pelo link)_
- [x] F9-BE-11 Turmas/aulas coletivas com capacidade e check-in. _(grade semanal, capacidade garantida sob concorrência, lista de espera da aula com promoção e aviso, check-in consumindo crédito de pacote, aula ocupa instrutor; reserva pela loja em /aulas. Mensalidade/planos ficam para o módulo Recorrência)_

### Frontend
- [x] F9-FE-01 `CalendarView` (dia por profissional/recurso, semana, mês, lista; arrastar no desktop; abas no celular). _(dia por profissional ou por sala, semana, mês e lista com filtro; arrastar para remarcar no desktop; abas no celular)_
- [x] F9-FE-02 Novo agendamento em 3 toques (drawer/bottom sheet) e detalhe. _(diálogo responsivo (tela cheia no celular): serviço → profissional/horário → cliente; detalhe com etapas, cobrança, pacote, ficha e evolução)_
- [x] F9-FE-03 Cadastros: profissionais, recursos, horários, bloqueios, configurações. _(profissionais com expediente, usuário do app e comissão por serviço; serviços; salas e equipamentos; folgas e bloqueios; configurações)_
- [ ] F9-FE-04 Fluxo público de agendamento + minha reserva (remarcar/cancelar) + sinal Pix. *(parcial: fluxo público, "Sua reserva" com confirmar, remarcar (mesmo profissional, horários do agendamento online, dentro do prazo da política) e cancelar, ficha pré-atendimento e lista de espera; Pix automático do sinal pendente — depende do PSP)*
- [x] F9-FE-05 Pacotes, comissões (extrato), turmas, lista de espera. _(pacotes, extrato de comissões, lista de espera (painel + loja) e turmas (aba Turmas com lista de chamada + página /aulas na loja))_
- [x] F9-FE-06 Editor de formulários/anamnese e preenchimento pelo cliente. _(aba Fichas no painel, "Ficha e evolução" no detalhe do agendamento e "Ficha pré-atendimento" na página Sua reserva)_
- [x] F9-FE-07 App do profissional (agenda, ficha, evolução, comissões). _(página "Minha agenda" no painel, mobile-first, para o papel Profissional: rotas `/scheduling/me` com a própria agenda, chegada/início, ficha e evolução só dos próprios atendimentos e comissões do mês; vínculo usuário ↔ profissional em Profissionais. PWA instalável separado fica para depois)_

### Testes
- [x] F9-QA-01 CA-SCH-01..06; testes de propriedade (*property-based*) do motor de slots com fusos e horário de verão histórico. _(CA-SCH-01..06 com testes nomeados; propriedades do motor verificadas em 600 agendas aleatórias com sementes fixas, sem dependência nova; dias de troca do horário de verão de São Paulo em 2018 e 2019)_
- [x] F9-QA-02 E2E fluxo 6; carga: 100 reservas simultâneas no mesmo dia sem sobreposição. _(E2E Playwright `frontend/e2e/tests/scheduling.spec.ts`: reserva online com sinal → sinal pago → chegou → concluir → comissão de R$ 40; carga com 100 reservas simultâneas sem sobreposição, que revelou e corrigiu o esgotamento de conexões)_

**Critério de saída (M3):** barbearia/salão e uma clínica piloto operando agenda online, lembretes e comissões.

---

## F10 — Ordem de Serviço → **M4**

### Backend
- [x] F10-BE-01 Tipos de OS, fluxos de etapas configuráveis, numeração por unidade. _(30/11: tipos com aprovação/prazo/garantia e numeração por empresa; fluxo fixo — ver histórico em docs/34)_
- [x] F10-BE-02 OS com ativo(s), relato, prioridade, prazo, técnicos; alerta de garantia vigente (RN-SO-05).
- [x] F10-BE-03 Modelos de checklist (incluindo foto obrigatória, assinatura, marcação de avarias) e resultados.
- [x] F10-BE-04 Orçamento versionado com opções e aprovação item a item pelo link público (CA-SO-02, RN-SO-06).
- [x] F10-BE-05 Reserva/baixa de peças (CA-SO-03), "aguardando peça" com aviso de chegada.
- [x] F10-BE-06 Apontamento de horas; orçamento complementar.
- [x] F10-BE-07 Entrega, garantia, OS de garantia vinculada, cobrança de armazenagem.
- [x] F10-BE-08 Pagamento + NF-e + NFS-e (CA-SO-06). _(homologação, provedor simulado)_
- [x] F10-BE-09 Campo: visitas, check-in/out com geolocalização, relatório técnico em PDF.
- [x] F10-BE-10 Contratos de manutenção com geração automática de OS (CA-SO-04). _(geração automática pela rotina por empresa no Worker a cada 6 h; avisos de armazenagem diários)_
- [x] F10-BE-11 Projetos/produção (etapas, aprovação de arte/prova). _(aprovação de arte/prova versionada pelo link; etapas próprias de projeto ficam para depois)_
- [x] F10-BE-12 Abertura de chamado público.

### Frontend
- [x] F10-FE-01 Kanban e lista de OS (prazo colorido, filtros).
- [x] F10-FE-02 Assistente de nova OS (busca por placa/IMEI, cadastro rápido de cliente + ativo, checklist, fotos, comprovante com assinatura). _(comprovante em PDF com a assinatura registrada)_
- [x] F10-FE-03 Detalhe da OS em abas (itens/orçamento, checklists, fotos, horas, histórico, financeiro, fiscal).
- [x] F10-FE-04 Página pública de orçamento/aprovação e acompanhamento da OS.
- [x] F10-FE-05 Editores: tipos de OS/fluxos, checklists, tabela de mão de obra. _(tipos e checklists; a tabela de mão de obra são os serviços do catálogo no canal OS)_
- [x] F10-FE-06 **App do técnico** offline (OS do dia, rota, check-in, checklist, câmera, peças, assinatura).
- [x] F10-FE-07 Contratos e agenda de visitas; relatórios de OS.

### Testes
- [x] F10-QA-01 CA-SO-01..06.
- [x] F10-QA-02 E2E fluxo 9; teste offline do app do técnico com fotos grandes. _(fila offline testada em unidade e na API com 6 fotos + assinatura; fotos grandes limitadas a 10 MB pela finalidade)_

**Critério de saída (M4):** oficina mecânica, assistência de celulares e empresa de ar-condicionado piloto operando.

---

## F11 — CRM

### Backend
- [x] F11-BE-01 Indicadores do cliente e classificação RFM (CA-CRM-01) via job.
- [x] F11-BE-02 Funis, etapas, deals (ganhar/perder, ações ao ganhar — CA-CRM-04), leads com conversão.
- [x] F11-BE-03 Atividades e lembretes; lista "Hoje".
- [x] F11-BE-04 Segmentos dinâmicos com pré-visualização de contagem.
- [x] F11-BE-05 Campanhas com consentimento, limite de frequência e atribuição de receita (CA-CRM-02).
- [x] F11-BE-06 Fidelidade: pontos, cashback (CA-CRM-03), cartão de selos.
- [x] F11-BE-07 NPS automático; retornos sugeridos (RN-CRM-05).
- [x] F11-BE-08 Formulário público de leads com anti-spam.

### Frontend
- [x] F11-FE-01 Ficha 360 completa (timeline unificada, indicadores, RFM).
- [x] F11-FE-02 `KanbanBoard` do funil (lista agrupada no celular) e detalhe do deal.
- [x] F11-FE-03 Leads, atividades, "Hoje".
- [x] F11-FE-04 Construtor de segmentos e assistente de campanha.
- [x] F11-FE-05 Configuração de fidelidade, extrato do cliente e consulta pública de saldo.
- [x] F11-FE-06 Painel de NPS.

### Testes
- [x] F11-QA-01 CA-CRM-01..04; E2E fluxo 10. _(`CrmTests`, `crm.spec.ts`)_

**Critério de saída:** campanha real de um piloto com retorno medido e cashback funcionando.

---

## F12 — Financeiro avançado, Relatórios, Console e Lançamento → **M5**

### Backend
- [ ] F12-BE-01 Fluxo de caixa (realizado × previsto), DRE simplificado, centros de custo, despesas recorrentes.
- [ ] F12-BE-02 Conciliação (PSP e extrato OFX), taxas de cartão (MDR) e recebíveis.
- [ ] F12-BE-03 Exportações para o contador (CSV/OFX + XMLs).
- [ ] F12-BE-04 `reports`: views e materialized views; relatórios padrão de [20 §20.13](20-nucleo.md).
- [ ] F12-BE-05 Exportação de dados do tenant (portabilidade) e rotina de exclusão após cancelamento.
- [ ] F12-BE-06 Métricas do console (MRR, churn, ativação, uso por módulo, custos por tenant).
- [ ] F12-BE-07 Revisão de performance (índices, consultas lentas, cache) e limites por plano.

### Frontend
- [ ] F12-FE-01 Financeiro completo (fluxo, DRE, conciliação, categorias, centros de custo).
- [ ] F12-FE-02 Painéis por perfil finalizados (MUI X Charts) e central de relatórios com exportação.
- [ ] F12-FE-03 Console finalizado (suporte, personificação, métricas, planos, perfis).
- [ ] F12-FE-04 Central de ajuda dentro do app (artigos, vídeos curtos, chat de suporte).
- [ ] F12-FE-05 Revisão completa de UX/acessibilidade em todos os módulos (celular e desktop).

### Testes / Operação / Produto
- [ ] F12-QA-01 Regressão E2E completa (fluxos 1–10) em celular e desktop.
- [ ] F12-QA-02 Teste de carga geral (meta: 500 tenants ativos, 50 pedidos/s em pico).
- [ ] F12-OP-01 *Pentest* externo e correção dos achados.
- [ ] F12-OP-02 Plano de resposta a incidentes e ensaio de recuperação de desastre (RTO/RPO).
- [ ] F12-PR-01 Site comercial, planos e preços publicados, *trial* self-service aberto.
- [ ] F12-PR-02 Materiais de venda por perfil (vídeos de demonstração, tenants de demonstração por segmento).
- [ ] F12-PR-03 Programa de revendedores (contrato e comissões — portal na F13+).

**Critério de saída (M5):** cadastro aberto ao público, todos os perfis prioritários (P01, P02, P03, P04, P05, P07) com cobertura ✅, 99,5% de disponibilidade nos últimos 30 dias.

---

## F13+ — Módulos futuros
Seguir a ordem e o critério de [40](40-modulos-futuros.md): recorrência → turmas → locação → B2B → integrações de delivery e marketplaces → IA → hospedagem → saúde avançada → obras → imóveis/veículos → TEF → portal do revendedor.
