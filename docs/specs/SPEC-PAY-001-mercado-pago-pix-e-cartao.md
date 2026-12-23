# SPEC-PAY-001 — Pix e cartão na loja virtual com Mercado Pago

Status: Aprovada (2026-12-23)
Módulo: `payments` (com `ecommerce`, `sales` e `finance`)  ·  Fase: F3  ·  Autor: Claude, a pedido de Willian  ·  Data: 2026-12-23
Specs relacionadas: [20-nucleo.md](../20-nucleo.md) §20.8 (RN-PAY-01..04), [30-ecommerce.md](../30-ecommerce.md) (RN-ECO-01..05), [ADR-001](../adr/ADR-001-psp-mvp.md)

## 1. Contexto e problema
A loja virtual já fecha pedidos, mas o Pix é **simulado**: o QR Code não recebe dinheiro. Cartão não existe no checkout. Sem isso, nenhum lojista vende de verdade.

Cada lojista vai conectar a **própria conta Mercado Pago**. O dinheiro cai direto nela; a MAWI não recebe, não guarda e não repassa valores.

### O que existe hoje e precisa ser corrigido
A leitura do código em 23/12/2026 mostrou pontos inofensivos com o simulador, mas graves com dinheiro real:

| # | Situação atual | Risco |
|---|---|---|
| 1 | A reconciliação (`PaymentReconciliationBackgroundService`) roda sem empresa definida, e o filtro por empresa não devolve cobranças | Webhook perdido = pedido pago que nunca é confirmado |
| 2 | A reconciliação vence a cobrança **antes** de consultar o PSP | Pix pago no último minuto vira "vencido" |
| 3 | `ExpireCheckoutSessionsCommand` só roda quando alguém chama o endpoint | Pedido abandonado prende o estoque para sempre |
| 4 | O PSP simulado é o único registrado, sem trava para produção | Cliente paga um QR falso; "simular pagamento" quita pedido real |
| 5 | O handler do webhook trata qualquer erro como "já processado" | Falha passageira perde a confirmação |
| 6 | O desconto no Pix e as parcelas da tela Pagamentos não chegam ao checkout | O lojista configura e nada muda |
| 7 | Se a cobrança Pix falha, o checkout conclui sem QR e já esvaziou o carrinho | Cliente fica sem ter como pagar |

## 2. Histórias de usuário
- Como **lojista**, quero **conectar meu Mercado Pago com um botão**, para **receber na minha conta sem copiar chaves**.
- Como **cliente**, quero **pagar com Pix e ver a confirmação sozinha**, para **não precisar mandar comprovante**.
- Como **cliente**, quero **parcelar no cartão sem sair da loja** e, se o cartão for recusado, **tentar de novo sem refazer o pedido**.
- Como **lojista**, quero **devolver o dinheiro pelo pedido**, para **atender trocas e desistências**.

## 3. Regras de negócio
### Conexão da conta
- RN-PAY-05: Cada empresa conecta a própria conta por OAuth (com PKCE). Só quem tem `payments.accounts.manage` conecta ou desconecta. A autorização vale uma vez, por 10 minutos, e só para o usuário e a empresa que a iniciaram.
- RN-PAY-06: Tokens ficam criptografados (`ISensitiveDataProtector`) e nunca aparecem em resposta de API, log ou auditoria. O token dura 180 dias; o sistema renova quando faltarem 30. Se a renovação falhar, avisa o lojista e tenta de novo todo dia.
- RN-PAY-07: Sem conta conectada, Pix e cartão **não aparecem** na loja. Em produção, o PSP simulado fica desligado; ligá-lo exige configuração explícita, e a aplicação não inicia com ele em `Production`.
- RN-PAY-08: Desconectar esconde as formas de pagamento na hora. As credenciais ficam guardadas só enquanto houver cobrança em aberto e, depois, são apagadas.

### Confirmação e segurança do dinheiro
- RN-PAY-09: O webhook é só um aviso. Com a assinatura válida, o sistema **consulta a cobrança no Mercado Pago com o token daquela loja** e confere referência, valor, moeda e conta. Qualquer diferença não confirma o pedido e gera alerta.
- RN-PAY-10: A cobrança é gravada antes de chamar o Mercado Pago, com chave de idempotência própria. Se a chamada cair no meio, a repetição usa a mesma chave e não cobra de novo.
- RN-PAY-11: Um pedido tem no máximo uma cobrança em aberto. Para trocar de Pix para cartão, o Pix anterior é cancelado no Mercado Pago primeiro; se ele já foi pago, vale o Pix.
- RN-PAY-12: Dinheiro que entrar para um pedido já cancelado, ou acima do saldo do pedido, é **devolvido automaticamente por inteiro**, com aviso ao lojista e ao cliente. Se a devolução falhar (ex.: sem saldo na conta), vira alerta para o lojista resolver.
- RN-PAY-13: Antes de vencer uma cobrança ou cancelar um pedido por prazo, o sistema consulta o Mercado Pago.

### Pix
- RN-PAY-14: O Pix vale 30 minutos (o mínimo do Mercado Pago). O pedido e a reserva vencem 5 minutos depois, para dar tempo à última confirmação.
- RN-PAY-15: O desconto no Pix, quando configurado e **salvo** pelo lojista, incide sobre os produtos (não sobre o frete), aparece no resumo antes de pagar e é recalculado no servidor.

### Cartão
- RN-PAY-16: Número, validade e código de segurança são digitados nos campos do próprio Mercado Pago. Nosso servidor recebe só o token (RN-ECO-04) e não o grava. Guardamos apenas bandeira, quatro últimos dígitos e parcelas.
- RN-PAY-17: O lojista define se aceita cartão, o máximo de parcelas e a parcela mínima. As opções e os juros mostrados vêm do Mercado Pago, conforme a conta do lojista. O campo "juros ao mês" da nossa tela não vale para a loja virtual e deixa de aparecer nesse canal.
- RN-PAY-18: Cartão recusado mantém o pedido e a reserva por 30 minutos. O cliente pode tentar outro cartão ou mudar para Pix. Limite: 5 tentativas por pedido e 10 por IP por hora.
- RN-PAY-19: "Em análise" não é recusado nem pago. O pedido fica reservado até a resposta, sem nova tentativa nesse meio-tempo. Após 2 dias, o lojista recebe um aviso.
- RN-PAY-20: E-mail passa a ser obrigatório para Pix e cartão (exigência do Mercado Pago). CPF ou CNPJ é obrigatório no cartão. No WhatsApp nada muda.

### Estorno e contestação
- RN-PAY-21: Estorno total ou parcial em até 180 dias da aprovação, com motivo e permissão `payments.refunds.manage`. Nunca passa do valor pago menos o já devolvido.
- RN-PAY-22: Cancelar um pedido pago pergunta se o valor deve ser devolvido. Estorno não devolve produto ao estoque sozinho: isso segue o fluxo de devolução.
- RN-PAY-23: Estorno feito direto no Mercado Pago e contestação do cliente (chargeback) também atualizam o pedido e o financeiro e avisam o lojista. Na v1, a defesa é feita no painel do Mercado Pago.

## 4. Critérios de aceite (viram testes)
- CA-PAY-03: **Dado** um lojista autorizado, **quando** aprova a conexão no Mercado Pago, **então** a tela mostra "Conectado" e o banco guarda os tokens criptografados.
- CA-PAY-04: **Dado** um código de autorização vencido, repetido ou de outra empresa, **quando** é enviado, **então** é recusado e nada é gravado.
- CA-PAY-05: **Dado** uma loja sem conta conectada, **quando** o cliente abre o checkout, **então** não vê Pix nem cartão, e a API recusa essas formas.
- CA-PAY-06: **Dado** o ambiente de produção com o PSP simulado ligado, **quando** a aplicação inicia, **então** ela para com um erro claro.
- CA-PAY-07: **Dado** um Pix gerado, **quando** chega o webhook assinado e a consulta diz "pago", **então** o pedido fica pago, o estoque baixa e a tela do cliente muda sozinha.
- CA-PAY-08: **Dado** um webhook com assinatura errada, **então** a resposta é 401 e nada muda.
- CA-PAY-09: **Dado** um webhook válido cujo valor, referência ou conta não batem na consulta, **então** o pedido não é confirmado e há alerta.
- CA-PAY-10: **Dado** o mesmo aviso três vezes ao mesmo tempo, **então** há um só pagamento no pedido e um só lançamento no financeiro.
- CA-PAY-11: **Dado** um webhook que nunca chega, **quando** a reconciliação roda, **então** o pedido fica pago, em cada empresa, sem ação de ninguém.
- CA-PAY-12: **Dado** uma falha passageira ao processar o webhook, **então** a resposta não é de sucesso e o reenvio confirma o pedido.
- CA-PAY-13: **Dado** que a conexão cai logo após criar a cobrança, **quando** o cliente repete, **então** recebe a mesma cobrança.
- CA-PAY-14: **Dado** um Pix não pago, **quando** o prazo termina, **então** o pedido é cancelado e o estoque volta sozinho.
- CA-PAY-15: **Dado** um Pix pago no último minuto, **quando** a rotina de vencimento roda, **então** o pedido fica pago, não cancelado.
- CA-PAY-16: **Dado** um pagamento para pedido já cancelado, **então** o valor é devolvido por inteiro uma única vez e há aviso.
- CA-PAY-17: **Dado** 5% de desconto no Pix, produtos de R$ 100 e frete de R$ 20, **então** o Pix é de R$ 115 e o cartão, de R$ 120.
- CA-PAY-18: **Dado** um cartão aprovado em 3 parcelas, **então** o pedido fica pago e mostra bandeira, final e "3x".
- CA-PAY-19: **Dado** um cartão recusado, **então** o cliente vê o motivo em linguagem simples e paga o **mesmo** pedido com outro cartão ou Pix.
- CA-PAY-20: **Dado** a sexta tentativa de cartão no pedido, **então** ela é recusada sem chamar o Mercado Pago.
- CA-PAY-21: **Dado** um cartão em análise, **então** o cliente vê "Em análise", a reserva continua e a resposta final atualiza o pedido.
- CA-PAY-22: **Dado** parcelas acima do limite da loja, enviadas direto à API, **então** são recusadas.
- CA-PAY-23: **Dado** um pagamento com cartão, **então** número, código de segurança e token não aparecem no banco nem nos logs.
- CA-PAY-24: **Dado** um pedido pago de R$ 100, **quando** há estorno de R$ 30 e depois de R$ 80, **então** o primeiro é aceito e o segundo é recusado.
- CA-PAY-25: **Dado** dois cliques no botão de estornar, **então** há um único estorno.
- CA-PAY-26: **Dado** estorno ou contestação vinda do Mercado Pago, **então** pedido e financeiro refletem o valor e o lojista é avisado.
- CA-PAY-27: **Dado** duas lojas conectadas, **então** uma nunca vê, cobra ou estorna com a conta da outra, mesmo usando a mesma conta Mercado Pago.
- CA-PAY-28: **Dado** falha ao gerar o Pix, **então** o cliente pode tentar de novo no mesmo pedido.
- CA-PAY-29: **Dado** um token perto de vencer, **quando** a rotina roda, **então** ele é renovado; se falhar, o lojista é avisado.

## 5. Fora do escopo
- Taxa da MAWI sobre cada venda (split, RN-PAY-04), taxas do Mercado Pago no financeiro e extrato conciliado.
- Boleto, cartão salvo, dois cartões no mesmo pedido, carteira Mercado Pago, autenticação 3DS e captura manual.
- Maquininha, cartão no PDV e no cardápio digital. O **Pix** do cardápio, do painel e do link de pagamento usa a mesma porta e passa a ser real.
- Mensalidade do próprio SaaS (F1-BE-10).

## 6. Plano técnico
### 6.1 Domínio
- `PaymentAccount` (novo): provedor, conta externa, chave pública, tokens criptografados, validade e situação (`Connected`, `NeedsAttention`, `Disconnected`).
- `Charge`: ganha chave de idempotência, tentativa, parcelas, bandeira, final e motivo da recusa. Situações novas: `Creating`, `InReview`, `Rejected`, `PartiallyRefunded`, `Refunded`, `ChargedBack`.
- `ChargeRefund` (novo): valor, motivo, autor, situação e chave de idempotência.
- `PaymentConfirmedIntegrationEvent` passa a levar a forma real (hoje é sempre "Pix"). Novos eventos: `PaymentRefunded` e `PaymentChargedBack`.

### 6.2 Aplicação
- `IPaymentGateway` ganha cartão, consulta detalhada, cancelamento e estorno. Um seletor escolhe o PSP da empresa.
- **Um único** caso de uso, `SyncChargeCommand`, consulta o PSP e aplica o resultado. Webhook, reconciliação, vencimento e retorno do cartão passam por ele.
- Rotinas `ITenantRoutine`, que já rodam com a empresa definida: reconciliação (10 min), vencimento de pedidos (5 min) e renovação de tokens (diária). Elas substituem o serviço atual.
- `IOrderPayments.RegisterRefundAsync`, idempotente pela referência do estorno.

### 6.3 API
| Método | Rota | Permissão | Idempotente | Resposta |
|---|---|---|---|---|
| GET | `/payments/account` | `payments.accounts.manage` | sim | situação da conexão, sem segredos |
| POST | `/payments/account/mercadopago/authorize` | `payments.accounts.manage` | não | endereço de autorização |
| POST | `/payments/account/mercadopago/connect` | `payments.accounts.manage` | uso único | situação |
| DELETE | `/payments/account` | `payments.accounts.manage` | sim | situação |
| PUT | `/payments/channels/{canal}` | `payments.accounts.manage` (antes, `sales.orders.write`) | sim | configuração |
| POST | `/payments/webhooks/mercadopago` | pública, assinada | sim | 200, 401 ou 5xx |
| POST | `/payments/charges/{id}/refunds` | `payments.refunds.manage` | `Idempotency-Key` | estorno |
| GET | `/public/ecommerce/payment-options` | pública, por host | sim | formas, limites e chave pública |
| POST | `/public/ecommerce/checkout/{id}/payments` | pública, por host | sim (uma cobrança em aberto por pedido) | situação da compra |

O checkout passa a aceitar `card`. O pedido nasce uma vez; pagar é um passo repetível sobre ele. O retorno da autorização cai em uma página do painel com o usuário logado, que envia o código à API.

### 6.4 Banco
Migração só com acréscimos em `payments`:
- `payment_accounts` e `charge_refunds`, com `tenant_id` e RLS;
- `oauth_states`, com `tenant_id` e RLS, guardando só o hash do estado;
- `charge_index` (id da cobrança → empresa), sem RLS e sem dados pessoais, no molde de `payment_link_slugs`;
- colunas novas em `charges` e índice único parcial de uma cobrança em aberto por pedido.

### 6.5 Integração com o Mercado Pago
- **API de Orders** (`/v1/orders`), indicada por eles para integrações novas. Chamadas por `HttpClient`, com tempo limite e sem repetição cega.
- Pix: tipo `bank_transfer`, `expiration_time` de `PT30M`. Cartão: Card Payment Brick no navegador, com a chave pública da loja.
- Webhook no tópico de Orders, configurado uma vez no painel da aplicação MAWI. A assinatura é HMAC-SHA256 sobre `data.id`, `x-request-id` e `ts`, com comparação em tempo constante. O limite de resposta é 22 segundos e o reenvio ocorre a cada 15 minutos.
- A referência da cobrança só ajuda a achar a empresa; quem confirma é a consulta (RN-PAY-09).
- Variáveis novas: `MERCADOPAGO_CLIENT_ID`, `MERCADOPAGO_CLIENT_SECRET`, `MERCADOPAGO_WEBHOOK_SECRET`, `MERCADOPAGO_REDIRECT_URI`. Sem elas o sistema sobe normalmente e a tela mostra a conexão como indisponível.

**A comprovar no ambiente de testes antes do restante (F3-BE-14):**
1. criar Order com o token OAuth de outro vendedor, e a renovação desse token;
2. a chave pública do vendedor vir na autorização e funcionar no Brick;
3. o aviso de vendas dos vendedores conectados chegar ao webhook da aplicação;
4. o Brick respeitar o limite de parcelas da loja.

Se algum item falhar, a alternativa é a API de Payments, atrás da mesma porta, e esta spec é revisada antes de seguir.

### 6.6 Frontend
- **Painel → Configurações → Pagamentos:** cartão "Mercado Pago" com botão Conectar, nome da conta, situação e Desconectar. Sai o texto fixo "Ativo (Sandbox / Simulado)". Textos vão para o i18n.
- **Painel → pedido:** forma de pagamento, bandeira, final, parcelas, situação, botão "Devolver dinheiro" (total ou parcial) e histórico.
- **Loja → checkout:** só formas disponíveis, desconto do Pix visível e campos do cartão dentro da página.
- **Loja → pedido:** aguardando Pix, em análise, recusado (com "tentar de novo" e "pagar com Pix"), pago, vencido e devolvido.
- Celular primeiro: em `xs`, uma coluna e botão de pagar fixo; em `lg`, resumo ao lado.

### 6.7 Segurança e LGPD
- Só nome, e-mail, CPF/CNPJ e dados do pagamento vão ao Mercado Pago. O corpo do webhook não é guardado, apenas id, tipo e situação.
- Auditoria: conectar, desconectar e estornar. Tokens e segredos mascarados nos logs.
- Todo endpoint novo entra na suíte de isolamento.

### 6.8 Observabilidade
Métricas de cobranças por situação e de tempo até a confirmação. Alertas: assinatura inválida repetida, divergência na consulta, devolução automática que falhou, token sem renovação e cobrança em aberto há mais de 1 hora.

## 7. Plano de testes
| CA | Tipo | Onde |
|---|---|---|
| 03, 04, 05, 07 a 16, 19 a 22, 24 a 26, 28, 29 | Integração, com servidor falso do Mercado Pago | `MercadoPagoPaymentsTests` |
| 06 | Integração de inicialização | `PaymentsStartupTests` |
| 17, 18, 24 | Unidade de domínio | `ChargeTests`, `CheckoutTotalsTests` |
| 23 | Integração, varrendo banco e logs | `CardDataLeakTests` |
| 27 | Suíte de isolamento | `TenantIsolationSuite` |
| 05, 07, 18, 19, 21 | Tela (Vitest e Playwright) | `CheckoutView`, `OrderView`, `checkout.spec.ts` |

Além dos automáticos: roteiro no ambiente de testes do Mercado Pago (Pix, cartão aprovado, recusado e em análise, estorno) e, por fim, uma compra real de valor baixo com estorno na loja MAWI Baby.

## 8. Tarefas
**Etapa A — base e Pix**
- [ ] F3-BE-14 Prova no ambiente de testes (itens de §6.5) e adaptador do Mercado Pago
- [x] F3-BE-15 Conexão da conta, renovação de tokens e trava do PSP simulado
- [x] F3-BE-16 Webhook, `SyncChargeCommand` e rotinas por empresa (corrige §1, itens 1 a 5)
- [x] F3-BE-17 Pagamento repetível no checkout e desconto do Pix (corrige itens 6 e 7)
- [x] F3-FE-08 Tela de conexão e Pix real na loja

**Etapa B — cartão**
- [ ] F3-BE-18 Cartão, parcelas, recusa, análise e limite de tentativas
- [ ] F3-FE-09 Cartão no checkout e situações na página do pedido

**Etapa C — estorno**
- [ ] F3-BE-19 Estorno, devolução automática e contestação
- [ ] F3-FE-10 Estorno e detalhes do pagamento no pedido

**Fechamento**
- [ ] F3-QA-04 CA-PAY-03 a CA-PAY-29
- [ ] F3-OP-01 Aplicação no Mercado Pago, chaves no Coolify e compra real com estorno (Willian, com guia)

As três etapas entram antes de divulgar a loja: vender sem conseguir devolver o dinheiro não é aceitável.

## 9. Fontes (consultadas em 23/12/2026)
- Orders e migração: https://www.mercadopago.com.br/developers/pt/docs/checkout-api-orders/resources/migrate-payments-to-orders
- Pix: https://www.mercadopago.com.br/developers/pt/docs/checkout-api-orders/payment-integration/websites/pix
- Notificações: https://www.mercadopago.com.br/developers/pt/docs/checkout-api-orders/notifications
- Estornos: https://www.mercadopago.com.br/developers/pt/docs/checkout-api-orders/payment-management/refunds-cancellations
- OAuth: https://www.mercadopago.com.br/developers/pt/docs/security/oauth/creation

## 10. Histórico de alterações
| Data | Versão | Mudança | Autor |
|---|---|---|---|
| 2026-12-23 | 0.1 | Rascunho inicial | Claude |
| 2026-12-23 | 1.0 | Aprovada por Willian, sem mudanças | Claude |
| 2026-12-23 | 1.1 | Ajustes feitos ao implementar a etapa A: `charge_index` usa o id da cobrança, porque o id do Mercado Pago só existe depois da criação; sem registro de avisos recebidos, já que a sincronização é idempotente e trava a cobrança; rotas públicas em `/public/ecommerce`; formas aceitas e desconto do Pix só para dono e gerente; novo Pix no mesmo pedido até 3 min depois do prazo e no máximo 2 h após a compra; falha na renovação do token aparece na tela de Pagamentos, e o aviso ativo ao lojista (RN-PAY-06) entra com as notificações da etapa C | Claude |
