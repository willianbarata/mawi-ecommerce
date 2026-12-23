# ADR-001 — PSP do MVP

Status: Aceita para as vendas das lojas (Mercado Pago, 2026-12-23); mensalidade do SaaS em aberto (F0-PR-02)
Data: 2026-12-14

## Revisão aceita em 2026-12-23 (aprovada com a SPEC-PAY-001)
**Mercado Pago para o lojista receber as vendas**, com cada empresa conectando a própria conta por OAuth. Substitui a decisão abaixo no papel 2 (receber pelos tenants).

- **Por que mudou:** as subcontas do Asaas exigem conta-pai com CNPJ e, no período de avaliação, têm limite de 10 subcontas e de R$ 2.000 em cobranças por subconta. Com OAuth, o lojista usa a conta que já tem e o dinheiro cai direto nela.
- **O que se perde:** a API de Orders do Mercado Pago ainda não tem campo documentado para reter comissão. Enquanto a MAWI cobrar só mensalidade, isso não afeta. Se passar a cobrar taxa por venda (RN-PAY-04), esta decisão precisa ser revista.
- **Continua em aberto:** o PSP da mensalidade do SaaS (papel 1, F1-BE-10). O Asaas segue como candidato.
- **Plano:** [SPEC-PAY-001](../specs/SPEC-PAY-001-mercado-pago-pix-e-cartao.md).

## Contexto
Hoje todo recebimento passa pelo **PSP simulado** (`IPaymentGateway` em `Payments.Application/ChargeUseCases.cs`, só com `CreatePixAsync` e `QueryChargeStatusAsync`). Isso trava:

- Pix real na loja, no cardápio, no PDV, na mesa e no sinal do agendamento (F3-BE-06, F7-FE-03, F8-FE-02, F9-FE-04);
- cartão tokenizado, boleto e estorno (F3-BE-06);
- a **assinatura do próprio SaaS**: cobrança mensal por Pix Automático, cartão ou boleto (F1-BE-10, docs/00 §cobrança);
- o split da taxa da plataforma (RN-PAY-04) e a conciliação (RN-PAY-03, F12-BE-02).

O PSP precisa atender **dois papéis**:
1. **Cobrar os tenants** (a MAWI recebe a mensalidade);
2. **Receber pelos tenants** (o cliente final paga a pizzaria). Isso pode acontecer de dois jeitos: (a) cada tenant liga a própria conta do PSP, ou (b) a plataforma abre uma **subconta** para cada tenant e faz o split.

Requisitos que vêm da spec e do código:
- RN-PAY-01: confirmar só por webhook verificado ou consulta ao PSP;
- PCI: o número do cartão nunca passa pelo backend (tokenização no front);
- multi-tenant: o webhook precisa identificar a conta, para resolver o tenant (docs/10 §6);
- sandbox completo, para os testes de integração e E2E;
- onboarding da subconta (KYC) **por API**, sem o tenant sair do painel.

## Opções consideradas
Os valores foram consultados em 14/12/2026 em páginas públicas e são **referência, não proposta comercial**. Os três publicam promoções e tabelas que mudam; a cotação para o nosso volume é obrigatória antes de aceitar.

| Opção | Prós | Contras | Custo (referência pública) |
|---|---|---|---|
| **Asaas** | Uma integração cobre os dois papéis: assinaturas próprias (Pix, cartão e boleto), **subcontas criadas por API** (conta-filha com KYC), split por valor ou percentual, boleto sem tarifa de emissão, sandbox público. Foco em PMEs, o mesmo público dos nossos perfis | Não é banco de varejo (o tenant pode estranhar receber numa conta Asaas). Webhook autenticado por **token no cabeçalho**, não por HMAC (atende a RN-PAY-01 se combinado com a consulta ao PSP). Taxas promocionais com prazo | Pix aparece como R$ 1,99 por recebimento (promoção de R$ 0,99 por 3 meses; o blog cita isenção nas primeiras entradas do mês). Cartão aparece como 2,93% + R$ 0,29 em página de parceiro (promocional). Antecipação: 1,25% a.m. no cartão |
| **Efí (ex-Gerencianet)** | Instituição de pagamento com API Pix muito madura (mTLS, padrão do Bacen) e **Pix Automático** em produção. Split de Pix e de cobranças por percentual ou valor | Split **só entre contas Efí, até 20 por cobrança**, e **cobrança repassada por split não pode ser estornada**: isso conflita com troca e devolução (F7-FE-05) e com o cancelamento de pedido. Certificado mTLS por conta: mais trabalho para gerenciar subcontas | Pix em ~1,19% segundo comparativo de terceiros (não confirmado na Efí) |
| **Mercado Pago** | Marca conhecida pelo consumidor, checkout com saldo e crédito do MP, maquininhas Point (futuro do PDV/TEF). Marketplace por **OAuth** (o tenant autoriza a conta que já tem) | Split 1:1 por OAuth: um token por vendedor, com renovação. O split 1:N fica **restrito a carteira assessorada** (precisa do comercial). Documentação diverge (`marketplace_fee` × `application_fee`). Repasse e retenção a critério do MP. A conta do tenant é dele: o suporte da MAWI enxerga menos | Tabela por prazo de recebimento; não confirmada nesta consulta |

Pagar.me e Stone ficam para depois (docs/20 §pagamentos).

## Decisão (proposta)
**Asaas como PSP do MVP, no modelo de subcontas:**

1. A MAWI tem uma conta Asaas raiz. Ela cobra a mensalidade dos tenants (F1-BE-10) e é a dona das subcontas.
2. Cada tenant que ativar pagamentos online recebe uma **subconta criada por API** a partir do painel (dados da empresa + KYC). As credenciais da subconta ficam criptografadas em `PaymentAccount` (docs/20 §pagamentos).
3. O split da taxa da plataforma (RN-PAY-04) é configurado por plano. Em plano sem taxa, não há split.
4. **Saída para tenants que já têm conta própria** (Mercado Pago, Efí ou outro): fica para depois do M1, como segundo adaptador de `IPaymentGateway`. A porta já isola o domínio (ADR-000e).

Por que o Asaas: é a única das três opções em que **um contrato resolve assinatura do SaaS, recebimento do tenant e split** sem restrição de estorno (Efí) nem de aprovação comercial para o 1:N (MP). O público dele é o mesmo dos nossos perfis prioritários.

### Antes de mudar o status para "Aceita", confirmar com o comercial do Asaas
- [ ] Taxas para o nosso volume (Pix, cartão à vista e parcelado, boleto, antecipação) e a tarifa da subconta.
- [ ] **Pix Automático** disponível por API para a assinatura do SaaS.
- [ ] KYC da subconta 100% por API (documentos, selfie) e prazo de aprovação.
- [ ] Estorno total e parcial de cobrança com split.
- [ ] Webhook: autenticação, reenvio, ordem dos eventos e um identificador da subconta no payload.
- [ ] Contrato de responsabilidade (chargeback, MED do Pix) entre MAWI, tenant e Asaas.

## Consequências
- **A porta `IPaymentGateway` cresce:** cartão tokenizado (o SDK do Asaas tokeniza no front), boleto, estorno, verificação de webhook e onboarding de subconta (`IPaymentAccountProvisioner`). O PSP simulado implementa tudo para os testes continuarem sem rede.
- Webhook: `POST /api/v1/webhooks/payments/asaas`, autenticado pelo token. Por segurança, a confirmação **sempre** consulta a cobrança no Asaas antes de marcar o pedido como pago (RN-PAY-01). Idempotência pelo id do evento (CA-PAY-02 já cobre).
- A conciliação (F12-BE-02) lê o extrato da subconta pela API, em vez de OFX, para os recebimentos online.
- **Risco de concentração:** todos os tenants num só PSP. Mitigação: a porta permite um segundo adaptador. Revisar quando houver mais de 200 tenants com pagamentos ativos, ou se a taxa efetiva passar da concorrência em mais de 15%.
- Revisar este ADR no fim do M1 (pilotos).

## Fontes (consultadas em 14/12/2026)
- Asaas — preços e taxas: https://www.asaas.com/precos-e-taxas · https://blog.asaas.com/taxas-asaas/
- Efí — split Pix: https://dev.efipay.com.br/en/docs/api-pix/split-de-pagamento-pix/ · split de cobranças: https://dev.efipay.com.br/en/docs/api-cobrancas/split-de-pagamento/
- Mercado Pago — split 1:1 (pré-requisitos e marketplace): https://www.mercadopago.com.br/developers/pt/docs/split-payments/split-1-1/prerequisites · 1:N: https://www.mercadopago.com.ar/developers/pt/docs/checkout-api-orders/resources/split-payments-1-n
- Comparativo de terceiros (taxa da Efí): https://hackceleration.com/pt/labs/funcionalidades/gateway-de-pagamento-com-split
