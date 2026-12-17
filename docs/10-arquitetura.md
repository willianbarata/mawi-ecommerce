# 10 — Arquitetura de Software

Status: Rascunho v0.1 · 2026-11-24

## 1. Decisões principais (resumo)

| # | Decisão | Motivo |
|---|---|---|
| A1 | **Monólito modular** (um deploy, módulos isolados) | Equipe pequena. Isolamento de domínio sem o custo operacional de microsserviços. Um módulo pode virar serviço depois, se precisar |
| A2 | **DDD** com *bounded contexts* = módulos | Domínios diferentes (restaurante × OS × fiscal) com linguagem própria |
| A3 | **Clean Architecture** dentro de cada módulo (Domain → Application → Infrastructure) | Regras de negócio testáveis sem banco e sem HTTP |
| A4 | **CQRS leve** (comandos e consultas separados, mesmo banco) | Escrita com agregados ricos; leitura com SQL/projeções rápidas |
| A5 | **Multi-tenant em banco compartilhado** (`tenant_id` em todas as tabelas) + **Row-Level Security** do PostgreSQL | Custo baixo por cliente, migração única, isolamento em 2 camadas |
| A6 | **Comunicação entre módulos só por contratos**: eventos de integração (Outbox) ou interfaces públicas | Evita o "monólito bola de lama" |
| A7 | **Um schema PostgreSQL por módulo** | Fronteira física clara; sem FK entre schemas |
| A8 | **IDs UUID v7** gerados na aplicação | Ordenáveis, sem colisão, permitem criação offline (PDV) e idempotência |
| A9 | **API REST + OpenAPI**, cliente TypeScript gerado | Contrato único entre backend e frontend |
| A10 | **Integrações externas atrás de portas (Anti-Corruption Layer)** | Trocar de PSP/emissor fiscal/WhatsApp sem tocar no domínio |
| A11 | **Somente bibliotecas com licença permissiva** (MIT, Apache 2.0, BSD, LGPL só como dependência) | Produto comercial fechado. Ver §12 |

Cada decisão relevante vira um ADR em `docs/adr/` (modelo em `docs/templates/adr.md`).

---

## 2. Visão de contexto (C4 nível 1)

```
                  ┌───────────────────────── Usuários ─────────────────────────┐
                  │ Dono/gerente · Operadores · Cliente final · Super admin    │
                  └───────┬───────────────┬──────────────┬──────────────┬──────┘
                          │               │              │              │
                   ┌──────▼─────┐ ┌───────▼──────┐ ┌─────▼─────┐ ┌──────▼──────┐
                   │ Backoffice │ │ Storefront   │ │ PDV / App │ │ Console     │
                   │ (Next.js)  │ │ loja/cardápio│ │ garçom/KDS│ │ super admin │
                   │ app.mawi…  │ │ agenda (Next)│ │ PWA (Next)│ │ (Next.js)   │
                   └──────┬─────┘ └───────┬──────┘ └─────┬─────┘ └──────┬──────┘
                          └───────────────┴──── HTTPS ───┴──────────────┘
                                            │ REST + SignalR (tempo real)
                                  ┌─────────▼─────────┐
                                  │   Mawi.Api (.NET) │──► Workers (jobs, outbox)
                                  │  monólito modular │
                                  └──┬──────┬──────┬──┘
                       ┌─────────────┘      │      └──────────────┐
                ┌──────▼──────┐     ┌───────▼──────┐     ┌────────▼────────┐
                │ PostgreSQL  │     │ Redis        │     │ Object Storage  │
                │ (schemas)   │     │ cache/locks  │     │ S3/R2 (arquivos)│
                └─────────────┘     └──────────────┘     └─────────────────┘
       Externos: PSP (Pix/cartão/boleto) · API fiscal (NF-e/NFC-e/NFS-e) · WhatsApp Cloud API
                 · E-mail (SMTP/SES) · Frete (Melhor Envio/Frenet) · ViaCEP/BrasilAPI · iFood (futuro)
       Local na loja: MAWI Print Agent (Windows/Linux) → impressoras térmicas ESC/POS, gaveta, balança
```

---

## 3. Stack técnica

### Backend
| Item | Escolha |
|---|---|
| Runtime | **.NET 10 (LTS)**, C# 14 |
| Web | ASP.NET Core **Minimal APIs** agrupadas por módulo (`MapGroup`) |
| ORM | **EF Core 10 + Npgsql** (escrita); **Dapper** opcional para consultas pesadas |
| Banco | **PostgreSQL 17+** (alvo 18) |
| Mediação/CQRS | Dispatcher próprio e simples em `BuildingBlocks` (`ICommandHandler<T>`, `IQueryHandler<T,R>`, *pipeline behaviors*). Evita a licença comercial do MediatR (v13+) |
| Validação | **FluentValidation** (Apache 2.0) |
| Mapeamento | Manual (métodos `ToDto()`/*records*). Evita AutoMapper (licença comercial desde 2025) |
| Autenticação | ASP.NET Core Identity + JWT (access 15 min) + refresh token rotativo; MFA TOTP opcional |
| Autorização | Policies + permissões por recurso (`catalog.products.write`) + verificação de módulo contratado |
| Jobs agendados | **Quartz.NET** (Apache 2.0) ou `BackgroundService` + tabela de jobs; Outbox processado por worker |
| Tempo real | **SignalR** (pedidos novos, KDS, status de OS, impressão) com backplane Redis |
| Cache/locks | **Redis** (StackExchange.Redis) — cache de catálogo público, rate limit, idempotência |
| Logs/telemetria | **Serilog** + **OpenTelemetry** (traces, métricas) → Grafana/Loki/Tempo ou Seq |
| Documentação API | OpenAPI nativo do ASP.NET Core + **Scalar** UI |
| Resiliência | `Microsoft.Extensions.Http.Resilience` (Polly) para integrações |
| Arquivos | S3 compatível (Cloudflare R2 em produção; SeaweedFS local — a imagem da MinIO saiu do Docker Hub) com URLs pré-assinadas |
| PDF | Etiquetas, recibos e comandas: gerador próprio `Mawi.Infrastructure/Documents` (`SimplePdf` + `Barcodes`: EAN-13/EAN-8/Code 128, Helvetica WinAnsi, sem dependência). Documentos ricos (orçamento, relatórios): geração via HTML + Playwright. QuestPDF evitado (licença comercial acima de US$ 1M/ano) — 2026-11-26 |

### Frontend
Ver [50-frontend-ux.md](50-frontend-ux.md): Next.js (App Router) + React + TypeScript + **MUI** + TanStack Query + React Hook Form + Zod.

### Infraestrutura
| Item | Escolha inicial | Evolução |
|---|---|---|
| Containers | Docker + docker-compose (dev) | Kubernetes só se precisar |
| Hospedagem | VPS/Cloud (ex.: Hetzner, DigitalOcean, AWS Lightsail, Azure) com Docker | Serviços gerenciados (RDS/Azure PG) |
| Banco | PostgreSQL gerenciado com backup PITR | Réplica de leitura |
| CDN/DNS/SSL | Cloudflare (inclui SSL automático para domínios próprios dos clientes via *Cloudflare for SaaS*) ou Caddy com TLS on-demand | — |
| CI/CD | GitHub Actions | — |
| Segredos | Variáveis de ambiente + cofre (GitHub Secrets / Azure Key Vault / Doppler) | — |

---

## 4. Estrutura da solução (repositório único — *monorepo*)

```
mawi/
├─ backend/
│  ├─ Mawi.sln
│  ├─ src/
│  │  ├─ Host/
│  │  │  ├─ Mawi.Api/                  # composição: registra módulos, middlewares, auth, OpenAPI
│  │  │  └─ Mawi.Worker/               # outbox, jobs agendados, integrações assíncronas
│  │  ├─ BuildingBlocks/
│  │  │  ├─ Mawi.SharedKernel/         # Entity, AggregateRoot, ValueObject, DomainEvent, Result, Error, Money, Cpf, Cnpj...
│  │  │  ├─ Mawi.Application/          # ICommand, IQuery, handlers, behaviors (validação, log, transação), paginação
│  │  │  ├─ Mawi.Infrastructure/       # EF base, Outbox/Inbox, multitenancy, RLS, auditoria, cache, storage, clock
│  │  │  └─ Mawi.Web/                  # endpoints base, ProblemDetails, filtros, versionamento, rate limit
│  │  └─ Modules/
│  │     ├─ Platform/                  # cada módulo tem 4 projetos:
│  │     │  ├─ Mawi.Modules.Platform.Domain/
│  │     │  ├─ Mawi.Modules.Platform.Application/
│  │     │  ├─ Mawi.Modules.Platform.Infrastructure/   # EF DbContext, repositórios, endpoints, integrações
│  │     │  └─ Mawi.Modules.Platform.Contracts/        # eventos de integração + interfaces públicas + DTOs
│  │     ├─ Identity/  Organization/  Catalog/  Inventory/  Customers/  Sales/
│  │     ├─ Payments/  Fiscal/  Finance/  Notifications/  Files/  Audit/  Reports/
│  │     ├─ Crm/  Storefront/  Ecommerce/  FoodService/  Scheduling/  Pos/  ServiceOrders/
│  └─ tests/
│     ├─ Mawi.ArchitectureTests/       # NetArchTest: regras de dependência entre camadas/módulos
│     ├─ Modules/<Modulo>.UnitTests/
│     ├─ Modules/<Modulo>.IntegrationTests/   # Testcontainers (PostgreSQL real) + WebApplicationFactory
│     └─ Mawi.TenantIsolationTests/    # suíte obrigatória de isolamento entre tenants
├─ frontend/                           # pnpm workspaces + Turborepo
│  ├─ apps/
│  │  ├─ backoffice/                   # painel do lojista (todos os módulos)
│  │  ├─ storefront/                   # loja, cardápio, agenda pública, links públicos (multi-domínio)
│  │  ├─ pos/                          # PDV + app do garçom + KDS + app do técnico (PWA, offline)
│  │  └─ console/                      # super admin da plataforma
│  ├─ packages/
│  │  ├─ ui/                           # design system sobre MUI (tema, componentes, padrões)
│  │  ├─ api-client/                   # gerado do OpenAPI + hooks TanStack Query
│  │  ├─ i18n/                         # textos pt-BR + terminologia por perfil
│  │  ├─ utils/                        # formatação BRL, CPF/CNPJ, CEP, datas, máscaras
│  │  └─ config/                       # eslint, tsconfig, prettier compartilhados
│  └─ e2e/                             # Playwright
├─ agents/
│  └─ print-agent/                     # .NET Worker Service: impressão ESC/POS, gaveta, balança
├─ infra/
│  ├─ docker-compose.yml               # postgres, redis, storage (SeaweedFS S3), mailpit, seq/grafana
│  └─ deploy/                          # scripts e manifestos
├─ docs/                               # esta especificação
└─ .github/workflows/                  # CI/CD
```

### 4.1 Regras de dependência (verificadas por testes de arquitetura)

```
Domain        → SharedKernel                               (nada mais; sem EF, sem ASP.NET)
Application   → Domain, Mawi.Application, Contracts de OUTROS módulos
Infrastructure→ Application, Domain, Mawi.Infrastructure, Mawi.Web
Contracts     → SharedKernel (somente tipos primitivos/DTOs)
Api (host)    → Infrastructure de todos os módulos (apenas para registrar)
```

- ❌ Um módulo **nunca** referencia `Domain`, `Application` ou `Infrastructure` de outro módulo.
- ❌ Nenhuma consulta SQL atravessa schemas de outros módulos (exceção: módulo `Reports`, só leitura, via *views* publicadas).
- ✅ Comunicação síncrona: interface em `Contracts` (ex.: `ICatalogQueries.GetProductsForSale(ids)`), implementada pelo módulo dono.
- ✅ Comunicação assíncrona: evento de integração publicado via Outbox (ex.: `SaleCompletedIntegrationEvent`).

---

## 5. Padrões DDD adotados

### 5.1 Blocos táticos

| Bloco | Regra |
|---|---|
| **Aggregate Root** | Única porta de entrada para alterar o agregado; protege invariantes; tem `TenantId`, `Id`, `Version` (concorrência otimista via `xmin` do PostgreSQL) |
| **Entity** | Identidade própria dentro do agregado (ex.: `OrderItem`) |
| **Value Object** | Imutável, com validação no construtor: `Money`, `Quantity`, `Cpf`, `Cnpj`, `Email`, `Phone`, `Address`, `Cep`, `Percentage`, `TimeRange`, `LicensePlate`, `Slug` |
| **Domain Event** | Fato ocorrido dentro do módulo (`OrderPlaced`). Tratado na mesma transação |
| **Integration Event** | Fato publicado para outros módulos (`OrderPlacedIntegrationEvent`). Gravado no Outbox na mesma transação e entregue depois (pelo menos uma vez; consumidores idempotentes via Inbox) |
| **Repository** | Um por agregado, somente para escrita. Leitura usa *query services* |
| **Domain Service** | Regra que envolve mais de um agregado (ex.: `PizzaPricingService`) |
| **Specification** | Opcional, para regras de seleção reutilizáveis |
| **Result pattern** | Erros de negócio retornam `Result<T>` com `Error(code, message)`. Exceção só para o que é realmente excepcional |

### 5.2 Exemplo de agregado (referência de estilo)

```csharp
public sealed class Order : AggregateRoot<OrderId>
{
    private readonly List<OrderItem> _items = [];
    public IReadOnlyList<OrderItem> Items => _items;
    public OrderStatus Status { get; private set; }
    public Money Total => _items.Aggregate(Money.Zero, (acc, i) => acc + i.Total) - Discount + DeliveryFee;

    public Result AddItem(ProductSnapshot product, Quantity qty, IReadOnlyList<ModifierSelection> modifiers)
    {
        if (Status != OrderStatus.Draft) return OrderErrors.NotEditable;
        if (qty.IsZeroOrNegative) return OrderErrors.InvalidQuantity;
        _items.Add(OrderItem.Create(product, qty, modifiers));
        Raise(new OrderItemAdded(Id, product.ProductId, qty));
        return Result.Success();
    }
}
```

### 5.3 Fluxo de um comando

```
HTTP POST /api/v1/sales/orders
  → Endpoint (valida autenticação, permissão, módulo ativo)
  → Command (CreateOrderCommand)
  → Pipeline: Logging → Validation (FluentValidation) → Idempotency → UnitOfWork (transação)
  → Handler: carrega agregados, chama métodos de domínio, salva
  → SaveChanges: grava entidades + eventos de domínio (handlers síncronos) + Outbox (eventos de integração) + Auditoria
  → Response 201 + Location
Worker: lê Outbox → publica para consumidores dos outros módulos → marca Inbox (idempotência)
```

---

## 6. Multi-tenancy (crítico)

### 6.1 Modelo de dados
- Hierarquia: **Tenant** (conta contratante) → **Unidades** (`Establishment`: loja/filial com CNPJ próprio) → dados.
- Toda tabela de negócio tem `tenant_id uuid not null`. Tabelas por unidade também têm `establishment_id`.
- Índices compostos sempre começam por `tenant_id`.

### 6.2 Resolução do tenant

| Canal | Como o tenant é identificado |
|---|---|
| Backoffice / PDV / apps internos | *Claim* `tenant_id` no JWT (o usuário escolhe o tenant após o login, se tiver mais de um) + cabeçalho `X-Establishment-Id` para a unidade ativa |
| Storefront público (loja, cardápio, agenda) | **Host**: `pizzariadojoao.mawi.app` ou domínio próprio `pizzariadojoao.com.br` → tabela `platform.tenant_domains` (cache Redis) |
| Links públicos (aprovar orçamento, acompanhar pedido) | Token assinado na URL que carrega tenant + recurso |
| Webhooks externos (PSP, fiscal) | Identificador da conta/integração no payload → tenant |
| Jobs/Worker | Tenant gravado no registro do job/outbox; contexto restaurado antes de executar |

### 6.3 Isolamento em 3 camadas (defesa em profundidade)

1. **Aplicação:** `ITenantContext` obrigatório; EF Core **Global Query Filter** `e => e.TenantId == _tenant.Id` em todas as entidades; `SaveChanges` preenche e valida o `TenantId` (falha se divergir).
2. **Banco:** **Row-Level Security** do PostgreSQL em todas as tabelas de negócio:
   ```sql
   ALTER TABLE catalog.products ENABLE ROW LEVEL SECURITY;
   ALTER TABLE catalog.products FORCE ROW LEVEL SECURITY;
   CREATE POLICY tenant_isolation ON catalog.products
     USING (tenant_id = current_setting('app.tenant_id')::uuid);
   ```
   A aplicação executa `SET LOCAL app.tenant_id = '<id>'` no início de cada transação (*interceptor* do EF).
   O usuário de banco da aplicação **não** é *owner* das tabelas e não tem `BYPASSRLS`.
3. **Testes:** a suíte `Mawi.TenantIsolationTests` cria 2 tenants e verifica, para **todo endpoint registrado**
   (descoberto por reflexão), que o tenant B não lê nem altera dados do tenant A (retorno esperado: 404). O CI falha se um endpoint novo não estiver coberto.

### 6.4 Módulos contratados (licenciamento)
- `platform.tenant_modules (tenant_id, module_code, status, enabled_at, plan_limits jsonb)`.
- Endpoints declaram `.RequireModule(ModuleCodes.Pos)`; middleware responde **402/403** com código `module_not_enabled`.
- Limites do plano (usuários, unidades, notas/mês) validados em `IPlanLimitsService`.
- Frontend recebe `GET /api/v1/me/context` com módulos, permissões, perfil, terminologia e tema, e monta menus e rotas a partir disso.

### 6.5 Configuração por tenant
- `Settings` tipadas por módulo (JSONB validado por schema) com cache e invalidação por evento.
- **Campos personalizados** (`custom_field_definitions` + coluna `custom_fields jsonb` nas entidades extensíveis: produto, cliente, ativo, OS, agendamento, pedido), com índice GIN para busca.
- **Terminologia**: dicionário de chaves (`term.customer`, `term.asset`, `term.professional`...) por perfil, com sobrescrita por tenant.

---

## 7. Mapa de módulos (bounded contexts)

| Código | Módulo | Schema | Tipo | Responsabilidade |
|---|---|---|---|---|
| `platform` | Plataforma | `platform` | Núcleo | Tenants, planos, assinaturas do SaaS, módulos, domínios, perfis, onboarding, revendedores |
| `identity` | Identidade e acesso | `identity` | Núcleo | Usuários, login, MFA, papéis, permissões, convites, sessões |
| `org` | Organização | `org` | Núcleo | Empresa, unidades, horários, configurações, terminologia, campos personalizados |
| `catalog` | Catálogo | `catalog` | Núcleo | Produtos, serviços, variações, kits, complementos, preços, categorias, marcas, unidades de medida |
| `inventory` | Estoque | `inventory` | Núcleo | Locais, saldos, movimentos, lotes/validade, séries, inventário, compras/entradas |
| `customers` | Clientes | `customers` | Núcleo | Pessoas/empresas, contatos, endereços, ativos do cliente, consentimentos LGPD |
| `sales` | Vendas | `sales` | Núcleo | Pedido único de venda (todos os canais), orçamento, descontos, cupons, devoluções |
| `payments` | Pagamentos | `payments` | Núcleo | Cobranças Pix/cartão/boleto, PSPs, webhooks, estornos, split |
| `fiscal` | Fiscal | `fiscal` | Núcleo | NF-e, NFC-e, NFS-e, regras tributárias, CBS/IBS, XML/DANFE |
| `finance` | Financeiro | `finance` | Núcleo | Contas a receber/pagar, caixas, contas bancárias, fluxo de caixa, comissões, DRE |
| `notifications` | Notificações | `notifications` | Núcleo | WhatsApp, e-mail, SMS, push, modelos, fila de envio |
| `files` | Arquivos | `files` | Núcleo | Upload, imagens (redimensionamento), anexos, assinaturas |
| `audit` | Auditoria | `audit` | Núcleo | Trilha de alterações e ações sensíveis |
| `reports` | Relatórios | `reports` | Núcleo | Painéis, relatórios, exportações (leitura em views) |
| `crm` | CRM | `crm` | Comercial | Funil, oportunidades, tarefas, campanhas, segmentos, fidelidade, NPS |
| `storefront` | Vitrine | `storefront` | Comercial | Sites públicos do tenant: tema, páginas, domínio, SEO (base para loja, cardápio e agenda) |
| `ecommerce` | E-commerce | `ecommerce` | Comercial | Carrinho, checkout, frete, conta do comprador, avaliações |
| `foodservice` | Alimentação | `foodservice` | Comercial | Cardápio, delivery, mesas, comandas, KDS, praças, ficha técnica |
| `scheduling` | Agendamento | `scheduling` | Comercial | Agendas, serviços agendáveis, profissionais, recursos, pacotes, fila |
| `pos` | PDV | `pos` | Comercial | Terminais, sessões de caixa, vendas de balcão, offline, periféricos |
| `serviceorders` | Ordem de serviço | `serviceorders` | Comercial | OS, checklists, orçamento, aprovação, técnicos, garantia, contratos |

### 7.1 Eventos de integração principais

| Evento | Publicado por | Consumido por |
|---|---|---|
| `TenantCreated` | platform | org, identity, catalog (seed do perfil), notifications |
| `ModuleEnabled/Disabled` | platform | todos (seed de configurações do módulo) |
| `ProductCreated/Updated/PriceChanged` | catalog | storefront (cache), ecommerce, foodservice, pos (sync offline) |
| `StockLevelChanged` / `StockBelowMinimum` | inventory | ecommerce/foodservice (indisponível), notifications |
| `OrderPlaced` | sales | inventory (reserva), foodservice (KDS), notifications, crm |
| `OrderPaid` | sales | fiscal (emitir), finance (recebível), inventory (baixa), crm (fidelidade) |
| `OrderCanceled` / `OrderReturned` | sales | inventory (estorno), payments (reembolso), fiscal (cancelamento/devolução) |
| `PaymentConfirmed/Failed/Refunded` | payments | sales, finance, scheduling (sinal), serviceorders |
| `InvoiceAuthorized/Rejected/Canceled` | fiscal | sales, notifications (envio do DANFE/XML) |
| `AppointmentBooked/Confirmed/Canceled/NoShow/Completed` | scheduling | notifications, crm, sales (gerar venda), finance (comissão) |
| `ServiceOrderApproved/Completed/Delivered` | serviceorders | inventory, sales, notifications, crm |
| `CashSessionClosed` | pos | finance |
| `CustomerCreated/Merged/ConsentChanged` | customers | crm, notifications |

---

## 8. API — padrões

- Base: `/api/v1/{modulo}/{recurso}` (ex.: `/api/v1/catalog/products`). Público: `/api/v1/public/{tenant-host}/...` resolvido pelo host.
- JSON camelCase; datas ISO 8601 UTC (`DateTimeOffset`); dinheiro como **string decimal** `"129.90"` + `currency` (sem *float*).
- Paginação por cursor (`?cursor=&limit=50`) para listas grandes; por página (`?page=&pageSize=`) no backoffice.
- Filtros: `?q=` (busca), `?status=`, `?sort=name,-createdAt`.
- Erros: **RFC 9457 ProblemDetails** com `code` estável (`catalog.product.sku_duplicated`) + `errors` por campo.
- **Idempotência** obrigatória em POSTs de pagamento, venda, PDV e webhooks: cabeçalho `Idempotency-Key` (24 h no Redis + tabela).
- Concorrência otimista: `ETag`/`If-Match` (versão do agregado) nas edições.
- Rate limit por tenant e por IP (endpoints públicos).
- Versionamento: `v1` na URL; mudança incompatível gera `v2` do recurso, com período de convivência.
- OpenAPI gerado → `packages/api-client` via **orval** ou **openapi-typescript** (CI falha se o cliente estiver desatualizado).

---

## 9. Segurança

| Tema | Regra |
|---|---|
| Senhas | Hash do ASP.NET Identity (PBKDF2), política mínima, bloqueio após tentativas, verificação contra senhas vazadas (opcional) |
| Tokens | Access JWT 15 min; refresh rotativo com detecção de reuso; revogação por sessão/dispositivo |
| Web | Cookies `HttpOnly; Secure; SameSite=Lax` no BFF do Next.js; CSP; CORS restrito |
| Dados sensíveis | Criptografia em coluna (AES-GCM, chave por ambiente) para: senha de aparelho, dados de saúde, tokens de integração, certificados A1 |
| Certificado digital A1 | Guardado criptografado; preferir delegar ao provedor fiscal (upload do .pfx direto para ele) |
| PCI | **Nunca** trafegar número de cartão pelo backend: tokenização no front pelo SDK do PSP |
| Auditoria | Login, troca de permissão, cancelamento de venda/nota, desconto acima do limite, abertura de gaveta, exportação de dados |
| OWASP | Validação de entrada, *output encoding*, proteção contra SSRF nos webhooks/URLs, upload com verificação de tipo e tamanho |
| Dependências | Dependabot/Renovate + `dotnet list package --vulnerable` + `pnpm audit` no CI |

---

## 10. Tempo real e periféricos

- **SignalR hubs:** `/hubs/orders` (novos pedidos, status), `/hubs/kitchen` (KDS), `/hubs/pos` (sync), `/hubs/print` (agente de impressão). Grupos: `tenant:{id}:establishment:{id}:{canal}`.
- **MAWI Print Agent** (`agents/print-agent`): .NET Worker instalado no computador da loja. Autentica com token de dispositivo, conecta ao hub `/hubs/print`, recebe trabalhos (cupom, comanda de cozinha, etiqueta, via de entrega), imprime em ESC/POS (USB/rede/Bluetooth), abre gaveta e lê balança serial. Fila local para quando a internet cair.
- **Navegador:** leitor de código de barras USB funciona como teclado (sem integração); câmera do celular lê código via `BarcodeDetector`/ZXing; WebUSB/WebSerial como alternativa ao agente.

---

## 11. Offline (PDV e app do garçom)

- PWA com Service Worker; dados de catálogo, preços, clientes recentes e configurações em **IndexedDB** (Dexie).
- Vendas offline gravadas localmente com **UUID v7 gerado no cliente** e `Idempotency-Key`; fila de sincronização com repetição exponencial.
- NFC-e em **contingência offline** (tpEmis=9) quando suportado pelo provedor fiscal; transmissão posterior dentro do prazo legal.
- Conflitos: o servidor é a fonte da verdade para estoque e preço; venda offline é sempre aceita (estoque pode ficar negativo e gera alerta).

---

## 12. Licenças de dependências (cuidado)

| Biblioteca | Situação | Decisão |
|---|---|---|
| MediatR (v13+), AutoMapper (v15+), MassTransit (v9+) | Licença comercial desde 2025 | **Não usar.** Dispatcher próprio, mapeamento manual, Outbox próprio |
| FluentAssertions (v8+) | Licença comercial | Usar **Shouldly** ou **AwesomeAssertions** |
| QuestPDF | Gratuito abaixo de US$ 1M de receita anual | Pode usar; reavaliar ao crescer |
| MUI Core / MUI X Community | MIT | Usar. **MUI X Pro/Premium** (DataGrid avançado, Date Range) é pago: avaliar depois |
| Hangfire | LGPL (núcleo) + Pro pago | Preferir Quartz.NET |
| EF Core, Npgsql, Serilog, FluentValidation, Polly, Quartz.NET, Testcontainers, xUnit, NetArchTest, Bogus | MIT/Apache/BSD | Usar |

Toda nova dependência passa por checagem de licença no PR (ver [60](60-testes-qualidade-rotinas.md)).
