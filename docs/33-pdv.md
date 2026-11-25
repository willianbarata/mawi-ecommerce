# 33 — PDV / Frente de Caixa (`pos`)

Status: Rascunho v0.1 · 2026-11-24

## 1. Objetivo
Frente de caixa rápida, confiável e **que funciona sem internet**, para varejo, autopeças, mercados,
alimentação de balcão, salões (cobrança de atendimentos) e oficinas (balcão de peças). Roda no
navegador (PWA) em computador, tablet ou celular, com periféricos via Orbe Print Agent.

## 2. Conceitos
- `PosTerminal` (caixa físico/dispositivo registrado: unidade, nome, impressora, gaveta, balança, série NFC-e, local de estoque).
- `CashSession` (abertura → movimentos → fechamento) com operador.
- `CashMovement` (venda em dinheiro, troco, sangria, suprimento, recebimento de fiado, pagamento de despesa pelo caixa).
- A venda do PDV é um `Order` do núcleo (canal `Pos`).

## 3. Funcionalidades

**Caixa**
- Abertura com fundo de troco (valor sugerido = fechamento anterior).
- **Sangria** e **suprimento** com motivo, comprovante impresso e autorização (se acima do limite).
- Fechamento: conferência **cega** opcional (operador informa o que contou, sistema compara depois), contagem por cédula/moeda, totais por forma de pagamento, diferença (sobra/falta), relatório impresso (leitura X/Z gerencial).
- Reabertura apenas com permissão (auditada).
- Vários caixas simultâneos por unidade; um operador por sessão (troca de operador com PIN registrada).

**Venda**
- Tela única otimizada para teclado **e** toque: campo de busca sempre focado, leitor de código de barras (modo teclado), câmera do celular como leitor, busca por nome/SKU/código OEM/aplicação.
- Multiplicador (`3*` + código), quantidade decimal (kg/m), **balança** (peso lido do agente ou etiqueta EAN-13 com peso/preço embutido).
- Grade: ao bipar o código do produto pai, escolhe variação (tamanho/cor) em grade visual.
- Itens com complementos (alimentação) usando a mesma UI do cardápio.
- Desconto por item e no total (% ou R$) com limite por papel e autorização de supervisor.
- Cliente na venda (opcional): CPF na nota, busca rápida, cadastro rápido, ver crédito/cashback/fiado disponível.
- Vendedor da venda (comissão).
- **Pagamentos múltiplos**: dinheiro (com troco), Pix (QR dinâmico na tela/visor com confirmação automática), cartão (lançamento manual com bandeira/NSU no MVP → TEF/POS integrado na fase 2), crediário/fiado (parcelas e vencimentos), vale-troca/crédito, cashback, voucher/vale-refeição.
- Finalização gera NFC-e (automática ou opcional por venda, configurável) e imprime cupom/DANFE ou envia por WhatsApp/e-mail.
- **Venda em espera** (suspender e retomar) e várias vendas abertas no mesmo caixa.
- Cancelamento de item (antes de finalizar) e de venda (após, conforme regra fiscal) com permissão.
- **Orçamento/pré-venda**: vendedor monta no balcão ou no celular → caixa puxa pelo número e recebe (fluxo comum em autopeças e materiais de construção).
- Troca/devolução no caixa (busca a venda original por número/CPF/cupom) gerando vale-troca ou estorno.
- Recebimento de fiado e de contas (parcelas do crediário).
- Atalhos de teclado (F2 buscar cliente, F4 desconto, F6 pagamento, F8 suspender, F10 finalizar, Esc cancelar) com legenda visível.
- Consulta de preço e estoque (inclusive em outras unidades).

**Autopeças (perfil P02)**
- Busca por aplicação (marca/modelo/ano/motor) e por código OEM/fabricante/similar.
- Exibição de localização física da peça (rua/prateleira) para o separador.
- Venda para oficina (cliente PJ) com tabela de preço própria, limite de crédito e faturamento a prazo (boleto/fiado) com NF-e em vez de NFC-e.
- Encomenda de peça em falta (gera pedido de compra/aviso ao cliente quando chegar).

**Mercado (perfil P03)**
- Modo "fila rápida": tela simplificada, fonte grande, totalizador destacado, sem cliques desnecessários.
- Etiquetas de balança, pesagem direta, venda de produto a granel.
- Promoções automáticas (leve X pague Y, atacarejo — preço por quantidade).
- Visor do cliente (segunda tela/TV com itens e QR Pix) — fase 2.

**Offline**
- Catálogo, preços, promoções, clientes frequentes e configurações sincronizados para o dispositivo (IndexedDB).
- Venda, pagamento em dinheiro/cartão manual e NFC-e em **contingência offline** continuam sem internet; Pix exige internet (avisar).
- Indicador claro de status (online/offline/sincronizando, nº de vendas pendentes).
- Sincronização idempotente ao reconectar (ver [10 §11](10-arquitetura.md)).

## 4. Regras de negócio
- RN-POS-01: Não há venda sem sessão de caixa aberta no terminal.
- RN-POS-02: Troco só para pagamento em dinheiro; valor em dinheiro recebido ≥ parte em dinheiro.
- RN-POS-03: Total pago deve ser igual ao total da venda para finalizar (exceto fiado, que gera saldo devedor).
- RN-POS-04: Fiado respeita limite de crédito do cliente; acima do limite exige autorização.
- RN-POS-05: NFC-e acima do valor que exige identificação do consumidor (conforme legislação da UF) pede CPF/CNPJ.
- RN-POS-06: Sangria automática sugerida quando o dinheiro em caixa ultrapassa o limite configurado.
- RN-POS-07: Toda abertura de gaveta fora de uma venda é registrada (auditoria).
- RN-POS-08: Venda offline recebe número provisório local; o número definitivo e a autorização fiscal chegam após sincronizar (o cupom em contingência é válido).

## 5. Endpoints
`/pos/terminals` (+ `/pair` com código de pareamento) · `/pos/sessions` (+ `/open`, `/close`, `/movements`, `GET /{id}/report`) · `POST /pos/sales` (criação completa e idempotente, inclusive de vendas offline em lote: `POST /pos/sales/batch`) · `GET /pos/sync/catalog?since=` · `GET /pos/sync/customers?since=` · `GET /pos/sync/settings` · `POST /pos/sales/{id}/cancel` · `GET /pos/presales/{number}` · `POST /pos/returns`.

## 6. Telas (app `pos`)
1. Pareamento do dispositivo e login do operador (PIN).
2. Abertura de caixa.
3. **Tela de venda** — desktop: busca + lista de itens à esquerda, totais e ações à direita; celular/tablet: lista + barra inferior fixa com total e botão "Pagar".
4. Pagamento (formas como botões grandes, teclado numérico, troco em destaque, QR Pix).
5. Sucesso (imprimir/enviar/nova venda — Enter inicia nova venda).
6. Vendas do caixa (reimprimir, cancelar, trocar).
7. Sangria/suprimento.
8. Fechamento (contagem e relatório).
9. Pré-vendas para receber.
10. Configurações do terminal (impressora, gaveta, balança, atalhos, modo rápido).

## 7. Critérios de aceite
- CA-POS-01: Bipar 3 itens, pagar R$ 50 em dinheiro numa venda de R$ 43,70 mostra troco de R$ 6,30 e finaliza com 1 toque/Enter; tempo total da operação (sem leitura) < 2 s.
- CA-POS-02: Venda de R$ 100 paga com R$ 60 no Pix + R$ 40 no cartão registra dois pagamentos e uma NFC-e com os dois meios.
- CA-POS-03: Sem internet, o caixa conclui 20 vendas em dinheiro com NFC-e em contingência; ao reconectar, as 20 sobem uma única vez, transmitidas e autorizadas.
- CA-POS-04: Fechamento com R$ 512,00 contados e R$ 520,00 esperados registra falta de R$ 8,00 e lançamento no financeiro como "quebra de caixa".
- CA-POS-05: Etiqueta de balança `2 00123 0 01590 X` (código 00123, R$ 15,90) adiciona o item 00123 com preço R$ 15,90 (padrão de etiqueta configurável: preço ou peso).
- CA-POS-06: Caixa tentando desconto de 25% com limite de 10% recebe pedido de autorização; com PIN do gerente, aplica e audita.
