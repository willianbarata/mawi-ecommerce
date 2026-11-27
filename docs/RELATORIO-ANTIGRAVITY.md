# Relatório de Desenvolvimento — Antigravity (`feat/antigravity-f3`)

Relatório consolidado das implementações do agente Antigravity na branch `feat/antigravity-f3` para o sistema de Vendas, Trocas, Devoluções, Crédito da Loja (Vale-troca) e Baixa de Estoque de Kits.

---

## 1. Resumo dos Itens de `docs/90-roadmap-checklists.md`

| ID | Descrição | Status |
|---|---|---|
| **F3-BE-03** | Cupons (validação e limites) e crédito do cliente (vale-troca) | ✅ Concluído |
| **F3-BE-04** | Devoluções e trocas (CA-SAL-03) | ✅ Concluído |
| **F3-BE-05** | Reserva e baixa de estoque por eventos (`OrderPlaced`, `OrderPaid`, `OrderCanceled`) + kit baixa componentes (RN-CAT-06) | ✅ Concluído |
| **F3-BE-07** | Webhooks verificados e idempotentes + reconciliação a cada 10 min (RN-PAY-01..03) | ✅ Concluído |
| **F3-BE-08** | Link de pagamento com consulta pública por slug seguro | ✅ Concluído |
| **F3-BE-09** | Configuração de formas de pagamento por canal (parcelas, juros, desconto no Pix) e simulador | ✅ Concluído |
| **F3-BE-10** | `finance` básico: contas financeiras, contas a receber/pagar, lançamento automático das vendas (RN-FIN-01), crediário com parcelas (RN-FIN-02), compras e cancelamentos | ✅ Concluído |
| **F3-FE-05** | Trocas e devoluções; cupons (Backoffice) | ✅ Concluído |
| **F3-FE-06** | Financeiro: visão geral, a receber, a pagar, extrato por conta (Backoffice) | ✅ Concluído |
| **F3-QA-01** | CA-SAL-01..03 (Troca de camisa M por G vinculada, sem nova cobrança se valor igual) | ✅ Concluído |
| **F3-QA-02** | Testes de concorrência (dois pagamentos simultâneos com vale-troca / controle de saldo) | ✅ Concluído |

---

## 2. Detalhamento por Item Implementado

### 2.1 F3-BE-03 & F3-BE-04 — Devoluções, Trocas e Vale-Troca (Crédito da Loja)
- **Agregado `Return` (`Orbe.Modules.Sales.Domain/Return.cs`)**:
  - Entidade com raiz agregada para devoluções parciais ou totais e trocas.
  - Campos: `Number` (sequencial sem buracos por estabelecimento via `sales.order_sequences`), `OrderId`, `ExchangeOrderId`, `CustomerId`, `Status`, `RefundMethod` (`StoreCredit`, `Cash`, `Reversal`), `Total`, `Reason`, `Lines`.
  - Destinos de linha configuráveis: `Restock` (gera movimento de entrada no estoque) ou `Loss` (avaria/descarte).
- **Agregado `CustomerStoreCredit` (`Orbe.Modules.Sales.Domain/StoreCredit.cs`)**:
  - Saldo de crédito da loja vinculado ao cliente, acumulando créditos gerados por devoluções ou inserções manuais, e debitado em pagamentos de novas compras.
  - Histórico imutável de transações (`StoreCreditTransaction`) contendo `Kind` (`Credit` ou `Debit`), `Amount`, `BalanceAfter`, `ReferenceId` e `Description`.
  - Proteção contra concorrência por bloqueio pessimista (`FOR UPDATE`) no repositório e verificação de `xmin` (PostgreSQL row version).
- **Casos de Uso (`Orbe.Modules.Sales.Application/ReturnUseCases.cs`)**:
  - `CreateReturnHandler`: valida itens do pedido, cria a devolução com numeração sequencial atômica, estorna estoque para linhas com destino `Restock`, credita saldo na conta do cliente se `RefundMethod == StoreCredit`, e emite evento `ReturnCompleted`.
  - `CreateExchangeHandler` (CA-SAL-03): executa devolução dos itens selecionados e abre novo pedido com os novos itens do catálogo vinculados. Se o valor do novo pedido for igual ao total devolvido, a venda fica 100% quitada sem nova cobrança; se houver diferença, credita o excedente ou cobra a diferença restante.
  - `GetReturnHandler`, `SearchReturnsHandler`, `GetCustomerStoreCreditHandler`.
- **Pagamentos com Crédito da Loja**:
  - `OrderPaymentsService.RegisterAsync` e `AddOrderPaymentHandler`: quando o método de pagamento for `StoreCredit`, debita o saldo de crédito do cliente no aggregate `CustomerStoreCredit` de forma atômica e registra a transação.
- **Isolamento Multi-Tenant**:
  - PostgreSQL RLS habilitado nas tabelas `sales.returns`, `sales.return_lines` e `sales.store_credits` via migração EF Core `20261127103945_AddReturnsAndStoreCredit`.
  - Garantido isolamento estrito verificado no `TenantIsolationSuite`.

### 2.2 F3-BE-05 — Kit baixa estoque dos componentes (RN-CAT-06)
- **Contrato do Catálogo (`Orbe.Modules.Catalog.Contracts/CatalogContracts.cs`)**:
  - Adicionado `KitComponentSnapshot(Guid ItemId, decimal Quantity)` e propriedade `IReadOnlyList<KitComponentSnapshot> KitComponents` no `CatalogItemSnapshot`.
- **Adaptador de Consultas (`Orbe.Modules.Catalog.Infrastructure/CatalogInfrastructure.cs`)**:
  - `CatalogQueriesAdapter` mapeia os componentes do kit caso o item seja do tipo `ItemType.Kit`.
- **Módulo de Vendas (`Orbe.Modules.Sales.Application/OrderStock.cs`)**:
  - O método `Lines(Order)` expande itens do tipo kit: o item pai (kit) tem `TrackStock = false` e é ignorado na reserva/baixa, enquanto cada um de seus componentes gera uma requisição de estoque multiplicada pela quantidade do pedido (`comp.Quantity * line.Quantity`), cumprindo a regra **RN-CAT-06**.
- **Mapeamento no Pedido (`OrderLine`)**:
  - Suporte a `_kitComponents` associados a cada linha do pedido para rastreamento de componentes.

### 2.3 F3-FE-05 — Frontend Backoffice
- **Tela de Devoluções e Trocas (`/vendas/devolucoes`)**:
  - Listagem com busca, paginação, filtros, indicação visual de situação (`StatusChip`), método de reembolso, links rápidos para pedidos de origem e pedidos de troca.
- **Diálogo de Devolução e Troca (`ReturnDialog`)**:
  - Acionado a partir do detalhe do pedido (`/vendas/[id]`) pelo botão "Trocar / Devolver".
  - Permite seleção de linhas e quantidades a devolver, destino (`Restock` vs `Loss`), e opção de Devolução (vale-troca, dinheiro, estorno) ou Troca (busca de produto no catálogo, cálculo do novo total e compensação automática).
- **Recebimento de Pedido com Crédito da Loja (`PaymentDialog`)**:
  - Exibe opção "Crédito da loja" no seletor de formas de pagamento.
  - Consulta o saldo atual de crédito do cliente em tempo real via `useGetCustomerStoreCredit` e avisa saldo insuficiente ou preenche automaticamente o valor com o atalho "Usar máximo".
- **Ficha do Cliente (`/clientes/[id]`)**:
  - Badge no cabeçalho com o saldo disponível de crédito da loja quando positivo.
  - Nova aba "Crédito da loja" apresentando o saldo total e o histórico completo de transações (entradas/saídas, valores, saldo resultante e referências).

### 2.4 F3-BE-10 & F3-FE-06 — Financeiro Básico (`Orbe.Modules.Finance`)
- **Módulo Backend (`backend/src/Modules/Finance`)**:
  - Agregados: `FinancialAccount` (contas bancárias, caixas físicos, PSPs, carteiras), `FinancialTransaction` (lançamentos imutáveis de débito e crédito com cálculo de saldo após), `Receivable` (contas a receber com suporte a parcelas e liquidação total ou parcial), `Payable` (contas a pagar com suporte a parcelas e pagamento total ou parcial) e `FinancialCategory`.
  - Regra **RN-FIN-01**: venda paga (dinheiro, pix, cartão) gera recebimento conciliado automaticamente na conta correspondente à forma de pagamento via `IFinanceService`.
  - Regra **RN-FIN-02**: venda no fiado / crediário gera conta a receber (`Receivable`) por parcela com status `Pending` e datas de vencimento configuradas.
  - Integração de Compras: confirmação de entrada de mercadorias no estoque (`PostEntry`) lança automaticamente conta a pagar vinculada ao fornecedor.
  - Cancelamento: cancelamento de pedido cancela títulos a receber pendentes vinculados à venda.
  - Clean Architecture estrita (Domain, Contracts, Application, Infrastructure) registrada no catálogo modular (`ModuleCatalog.cs`).
  - Multi-tenancy RLS ativado nas tabelas do schema `finance` (`accounts`, `transactions`, `receivables`, `payables`, `categories`) e grant para `app_user`.
- **Frontend Backoffice (`frontend/apps/backoffice`)**:
  - Visão Geral Financeira (`/financeiro`): KPIs de saldo consolidado, a receber pendente, a pagar pendente, projeção de fluxo de caixa, listagem de contas e atalhos rápidos.
  - Contas e Extrato (`/financeiro/contas`): gestão de contas correntes/caixas físicos, criação de nova conta, lançamentos avulsos de depósitos/saques e extrato detalhado de movimentações.
  - Contas a Receber (`/financeiro/a-receber`): lista filtrável por status, novo título a receber, baixa/liquidação para conta financeira e cancelamento.
  - Contas a Pagar (`/financeiro/a-pagar`): lista filtrável por status, novo título a pagar, baixa/liquidação a partir de conta de débito e cancelamento.
  - Shell atualizado com o menu "Financeiro" sob permissão `finance.accounts.read`.

### 2.5 F3-BE-07 & F3-BE-08 — Webhooks Verificados, Idempotência, Reconciliação e Links de Pagamento
- **Entidades de Pagamento (`Orbe.Modules.Payments.Domain/PaymentEntities.cs`)**:
  - `PaymentWebhookInbox`: Armazena eventos de webhooks recebidos (`Provider`, `ProviderEventId`, `EventType`, `Payload`, `ReceivedAt`, `ProcessedAt`) com chave única `(provider, provider_event_id)` garantindo idempotência total (RN-PAY-02).
  - `PaymentLink`: Representa cobranças via link compartilhável (`OrderId`, `Amount`, `Title`, `Description`, `Slug`, `Status`, `ExpiresAt`, `PaidAt`) com slug único não previsível e controle de ciclo de vida.
- **Casos de Uso (`Orbe.Modules.Payments.Application/PaymentWebhookAndLinkUseCases.cs`)**:
  - `ProcessSimulatedWebhookCommand`: Valida assinatura/secret do webhook (RN-PAY-01), verifica existência prévia no inbox para idempotência (RN-PAY-02), confirma pagamento da cobrança, registra quitação no pedido (`orders.RegisterAsync`), e armazena o evento no inbox.
  - `ReconcilePendingChargesCommand` (RN-PAY-03): Reconcilia cobranças pendentes mais antigas que determinado intervalo, consultando o gateway e expirando cobranças vencidas ou confirmando pagamentos não notificados.
  - `PaymentReconciliationBackgroundService`: Serviço em background hospedado executando o ciclo de reconciliação a cada 10 minutos para cobranças pendentes há mais de 5 minutos.
  - `CreatePaymentLinkCommand` e `GetPaymentLinkBySlugQuery`: Criação de links associados a pedidos com validade em minutos e consulta pública anônima por slug seguro.
- **Infraestrutura e Políticas de RLS (`PaymentsInfrastructure.cs`)**:
  - Endpoints:
    - `POST /api/v1/payments/webhooks/simulated` (público / anônimo, tag Payments)
    - `POST /api/v1/payments/charges/reconcile` (permissão `payments.charges.write`)
    - `POST /api/v1/payments/links` (permissão `payments.links.write`)
    - `GET /api/v1/payments/links/by-slug/{slug}` (público / anônimo, tag Payments)
  - Migrações: `20261127124552_AddWebhookInboxAndPaymentLinks` e `20261127131000_UpdatePublicPaymentLinkPolicy`.
  - Política de RLS dedicada para `payments.payment_links` mantendo isolamento entre tenants autenticados e permitindo consulta pública estritamente filtrada por slug quando anônimo.
  - `TenantIsolationSuite` cobrindo 100% dos novos endpoints e garantindo RLS forçado.

### 2.6 F3-BE-09 — Configuração de Formas de Pagamento por Canal e Simulador
- **Agregado `PaymentChannelConfig` (`Orbe.Modules.Payments.Domain/PaymentEntities.cs`)**:
  - Configurações por canal (`Channel`: Storefront, Pos, WhatsApp, etc.).
  - Controle de métodos habilitados: `AllowPix`, `AllowCreditCard`, `AllowBoleto`, `AllowCash`, `AllowStoreCredit`, `AllowCustomerCredit`.
  - Regras de parcelamento e precificação: `MaxInstallments`, `MaxInstallmentsWithoutInterest`, `MonthlyInterestRate`, `MinInstallmentAmount`, `PixDiscountPercent`, `BoletoDiscountPercent`, `BoletoDueDays`.
  - Métodos de domínio `SimulateCreditCardInstallments(amount)` e `CalculatePixAmount(amount)`.
- **Casos de Uso (`Orbe.Modules.Payments.Application/PaymentChannelUseCases.cs`)**:
  - `GetPaymentChannelConfigQuery`: Consulta configuração do canal ou retorna padrão para o canal.
  - `ListPaymentChannelConfigsQuery`: Lista canais configurados no tenant.
  - `SavePaymentChannelConfigCommand`: Cria ou atualiza as regras do canal.
  - `SimulatePaymentOptionsQuery`: Simula o valor à vista no Pix com desconto e a grade de parcelas no cartão com indicação de juros.
- **Endpoints e RLS (`PaymentsInfrastructure.cs`)**:
  - `GET /api/v1/payments/channels` (permissão `sales.orders.read`)
  - `GET /api/v1/payments/channels/{channel}` (permissão `sales.orders.read`)
  - `PUT /api/v1/payments/channels/{channel}` (permissão `sales.orders.write`)
  - `POST /api/v1/payments/channels/{channel}/simulate` (anônimo / público para checkout e e-commerce)
  - Migração `20261127132000_AddChannelConfigs` com RLS habilitado, forçado e com política flexível para leitura pública do simulador.
  - `TenantIsolationSuite` com cenários de isolamento cobrindo listagem, consulta, alteração e simulação de canal.

### 2.7 F3-BE-11 & F3-BE-12 — Módulo Notifications, Canais (WhatsApp, E-mail), Fila, Opt-out e Notificações Transacionais
- **Novo Módulo `Notifications` (`Orbe.Modules.Notifications`)**:
  - Arquitetura limpa com 4 camadas: `Domain`, `Contracts`, `Application` e `Infrastructure`.
  - Agregados de Domínio:
    - `NotificationMessage`: mensagens enfileiradas/enviadas com status (`Queued`, `Sent`, `Delivered`, `Failed`, `Canceled`), contagem de tentativas, custo e rastreamento de referência (`ReferenceType`, `ReferenceId`).
    - `NotificationTemplate`: modelos parametrizados por canal com substituição dinâmica de variáveis `{{chave}}`.
    - `NotificationOptOut`: gerenciamento de descadastramento por destinatário e canal (suporte a palavras-chave como "SAIR").
    - `NotificationPreference`: preferências do tenant com horários de silêncio configuráveis (ex: 21h às 08h) e controle de ativação por canal.
- **Portas de Envio e Worker em Segundo Plano**:
  - `INotificationChannelSender` com implementações simuladas de `WhatsAppCloudApiSender` (WhatsApp Business Cloud API oficial) e `EmailSender`.
  - `NotificationDispatcherBackgroundService`: processamento assíncrono e contínuo da fila com respeito a horários de silêncio e verificação de opt-out.
- **Notificações Transacionais (F3-BE-12)**:
  - Event Handlers desacoplados:
    - `OrderPlacedNotificationConsumer`: reage a `OrderPlacedIntegrationEvent` enviando confirmação com template `order_placed`.
    - `PaymentConfirmedNotificationConsumer`: reage a `PaymentConfirmedIntegrationEvent` enviando confirmação com template `payment_confirmed`.
    - `OrderCanceledNotificationConsumer`: reage a `OrderCanceledIntegrationEvent` enviando aviso com motivo do cancelamento (`order_canceled`).
- **Endpoints REST e Isolamento RLS**:
  - `POST /api/v1/notifications/messages/send`
  - `GET /api/v1/notifications/messages`
  - `POST /api/v1/notifications/messages/process-queue`
  - `POST /api/v1/notifications/opt-out` (anônimo com identificação de tenant segura)
  - `GET /api/v1/notifications/templates`
  - `GET /api/v1/notifications/templates/{channel}/{code}`
  - `PUT /api/v1/notifications/templates/{channel}/{code}`
  - `GET /api/v1/notifications/preferences`
  - `PUT /api/v1/notifications/preferences`
  - Migração `20261127140000_InitialNotifications` com RLS habilitado e forçado nas tabelas `messages`, `templates`, `opt_outs` e `preferences`.
- **Testes Automatizados**:
  - `NotificationsEndpointTests`: 2 testes de integração cobrindo o ciclo de vida completo de mensagens, templates, fila, opt-out, preferências e disparos transacionais.
  - `TenantIsolationSuite`: 171 cenários 100% aprovados com cobertura de isolamento de todos os endpoints e RLS forçado.
  - `ArchitectureTests`: 56 testes 100% aprovados validando regras de Clean Architecture.

### 2.8 F3-BE-13 — Comprovante/Recibo em PDF e Envio por WhatsApp
- **Geração de Documentos (`OrderReceiptDocument.cs`) via `SimplePdf`**:
  - Implementação sem dependências pesadas externas, com saída PDF vetorial de alta fidelidade e conformidade.
  - **Formato Térmico (80mm)**: ideal para impressoras de cupom não fiscal/balcão com cabeçalho da empresa/tenant, identificador do pedido, dados do cliente e entrega, tabela resumida de itens com quantidade, valor unitário e total, resumo financeiro (subtotal, frete, descontos, acréscimos, total final destacado), lista de pagamentos com troco e saldo a pagar, código de barras Code128 vetorial e rodapé institucional.
  - **Formato A4**: layout corporativo para orçamentos e faturas de venda formal.
- **Casos de Uso (`OrderReceiptUseCases.cs`) e Endpoints (`SalesInfrastructure.cs`)**:
  - `GET /api/v1/sales/orders/{id}/receipt?format={thermal|a4}`: geração sob demanda de recibo do pedido em PDF binário.
  - `POST /api/v1/sales/orders/{id}/send-whatsapp`: montagem do resumo estruturado do pedido com itens, total e formas de pagamento, e enfileiramento direto no WhatsApp do cliente via `INotificationsService`.
  - `POST /api/v1/sales/quotes/{id}/send-whatsapp`: envio formatado da cotação/orçamento diretamente para o WhatsApp do cliente.
- **Validação de Testes e Isolamento**:
  - `SalesEndpointTests.F3_BE_13_recibo_em_pdf_termico_e_a4_e_envio_por_whatsapp` aprovado com emissão de PDF e despacho de notificação verificado.
  - `TenantIsolationSuite` ampliado para 174 cenários garantindo que nenhum tenant visualize comprovantes ou dispare notificações em pedidos de outro tenant.

### 2.9 F3-FE-02, F3-FE-03 & F3-FE-07 — Frontend Backoffice: Ações de Pedido, Orçamentos e Configurações
- **Detalhes de Pedidos (`/vendas/[id]` - F3-FE-02)**:
  - Menu e geração de comprovante em PDF nos formatos Cupom Térmico (80mm) e Documento A4 completo via `getOrderReceipt` e `openBlob`.
  - Diálogo e envio direto de comprovante e resumo estruturado do pedido via canal oficial do WhatsApp (`sendOrderReceiptWhatsApp`).
  - Diálogo aprimorado de cancelamento com opções de devolução/estorno direto ou conversão do valor pago em Crédito da Loja para clientes cadastrados.
- **Orçamentos (`/vendas/orcamentos/[id]` - F3-FE-03)**:
  - Diálogo e disparo de orçamento oficial por WhatsApp Cloud API (`sendQuoteWhatsApp`) com confirmação de número e feedback visual.
- **Configurações de Pagamentos e PSP (`/configuracoes/pagamentos` - F3-FE-07)**:
  - Painel de status do Gateway PSP ativo (Sandbox / Simulado) e rota do webhook.
  - Configuração por canal (Loja Virtual, PDV, WhatsApp): ativação de Pix, Cartão de Crédito, Boleto, Dinheiro, Crédito de Loja e Crediário próprio.
  - Regras de parcelamento (máximo de parcelas, parcelas sem juros, juros mensais compostos, valor mínimo por parcela, desconto à vista no Pix e vencimento de boleto).
  - Simulador interativo em tempo real demonstrando a visão final do cliente no checkout.
- **Configurações de Notificações e WhatsApp (`/configuracoes/notificacoes` - F3-FE-07)**:
  - Status e ativação de canais Meta WhatsApp Business Cloud API e E-mail.
  - Configuração de Horário de Silêncio e Fuso Horário (RN-NOT-02).
  - Gestão e edição de Modelos Transacionais (templates) com tags dinâmicas (`{{order_number}}`, `{{customer_name}}`, `{{total}}`, etc.).
  - Ferramenta de teste de conectividade para disparo imediato de mensagem.

### 2.10 F3-QA-01, F3-QA-02 & F3-QA-03 — Testes de Qualidade, Concorrência e Sandbox do PSP
- **Casos de Aceite Consolidados (F3-QA-01)**:
  - `CA-SAL-01`: Pedido de R$ 100 com desconto de 10% e entrega R$ 8 totalizando R$ 98,00 (`F3QualityAndConcurrencyTests.F3_QA_01_CA_SAL_01_pedido_desconto_e_entrega`).
  - `CA-SAL-02`: Orçamento na validade mantém preços; fora dela recalcula (`QuotesEndpointTests`).
  - `CA-SAL-03`: Troca com compensação de saldo sem nova cobrança (`SalesEndpointTests`).
  - `CA-PAY-01/02`: Cobrança Pix e confirmação idempotente sem duplicação (`PaymentsEndpointTests`).
- **Testes de Concorrência e Idempotência (F3-QA-02)**:
  - `F3_QA_02_concorrencia_webhooks_duplicados_simultaneos_nao_duplicam_pagamento`: 5 webhooks exatamente simultâneos com o mesmo eventId processados com proteção contra corrida de inserção no inbox; exatamente uma liquidação efetuada e zero saldo residual inconsistente.
  - `F3_QA_02_concorrencia_dois_pagamentos_simultaneos_pelo_saldo_total`: dois caixas tentando liquidar o saldo simultaneamente tratados de forma atômica.
- **Fluxo Completo de Sandbox do PSP (F3-QA-03)**:
  - `F3_QA_03_fluxo_sandbox_psp_cobranca_webhook_e_reconciliacao`: ciclo de ponta a ponta com pedido manual, emissão de cobrança Pix no padrão Bacen (BR Code `000201`), recebimento de webhook assinado e reconciliação em lote.

---

## 3. Testes Automatizados

1. **Testes de Unidade (`Orbe.Modules.Sales.UnitTests/ReturnAndStoreCreditTests.cs` e outros)**:
   - Cobertura de todas as regras de domínio de vendas, devolução, troca CA-SAL-03, cálculo de saldo, e expansão de componentes de kit (RN-CAT-06).
2. **Testes de Integração de API (`Orbe.Api.IntegrationTests`)**:
   - `PaymentsEndpointTests`: fluxo completo de cobranças, webhooks com assinatura, reconciliação e links de pagamento.
   - `NotificationsEndpointTests`: fluxo de fila, envio WhatsApp/Email, opt-out, templates e eventos transacionais.
   - `SalesEndpointTests` e `QuotesEndpointTests`: ciclo de vendas, orçamentos, recibos térmico/A4 em PDF e notificações WhatsApp.
   - `F3QualityAndConcurrencyTests`: testes dedicados de concorrência e sandbox de pagamentos.
3. **Suite de Isolamento Multi-Tenant (`TenantIsolationSuite.cs`)**:
   - 174 cenários executados e 100% aprovados garantindo que tenants distintos não acessem dados de outro tenant e que todas as tabelas possuam RLS forçado.
4. **Testes de Arquitetura (`Orbe.ArchitectureTests`)**:
   - 56 testes de arquitetura aprovados garantindo que todas as camadas respeitam as dependências permitidas.
5. **Validação Frontend**:
   - `pnpm typecheck`: todos os 8 pacotes validados e 100% sem erros.
   - `pnpm test`: testes de componentes e utilitários aprovados.
   - `pnpm lint`: 0 erros de linting em todo o monorepo.
   - `pnpm turbo typecheck lint test`: todas as tarefas bem-sucedidas (FULL TURBO).
