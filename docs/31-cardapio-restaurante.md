# 31 — Cardápio Digital e Restaurante (`foodservice`)

Status: Rascunho v0.1 · 2026-11-24

## 1. Objetivo
Atender restaurantes, hamburguerias, pizzarias, lanchonetes, açaiterias, bares, cafeterias, padarias,
confeitarias, marmitarias e food trucks (perfil P04) em **todos os canais**: delivery, retirada, mesa
(QR Code), garçom, balcão e encomendas. Usa os pedidos, pagamentos e fiscal do núcleo e a vitrine do `storefront`.

## 2. Submódulos

| Submódulo | Ativável separadamente | Resumo |
|---|---|---|
| **Cardápio digital** | ✅ | Cardápio online por link/QR, pedido delivery/retirada, pagamento online |
| **Salão** | ✅ | Mesas, comandas, app do garçom, QR na mesa, conta e divisão |
| **Cozinha (KDS) e impressão** | ✅ | Roteamento por praça de produção, tela da cozinha, impressão de comandas |
| **Delivery** | parte do cardápio | Áreas e taxas, entregadores, rotas, acompanhamento |
| **Encomendas** | ✅ | Bolos, salgados, festas: data de retirada, sinal, produção do dia |
| **Ficha técnica** | ✅ | Insumos por prato, CMV, baixa automática de estoque |

## 3. Cardápio digital

**Funcionalidades**
- Cardápio público por link (`pizzariadojoao.mawi.app` ou domínio próprio), QR Code impresso e link de WhatsApp/Instagram.
- Categorias com ícones/fotos, destaques, "mais pedidos", busca, selos (vegano, sem glúten, picante, novo), alérgenos.
- **Produto com complementos** (`ModifierGroup`): obrigatórios e opcionais, mín/máx, quantidade por complemento ("2× bacon"), complementos condicionais por tamanho.
- **Pizza**: tamanhos (broto, média, grande, família com nº de fatias e de sabores permitidos), **até 4 sabores** por pizza (configurável), borda, massa; **regra de preço**: pelo sabor mais caro (padrão), média dos sabores ou proporcional; exibição visual da pizza dividida.
- **Açaí/sorvete "monte o seu"**: tamanho → base → até N complementos grátis → adicionais pagos.
- **Combos** (lanche + batata + bebida à escolha) usando `Kit` do núcleo.
- **Cardápio por horário** (café da manhã, almoço executivo, noite) e **cardápio do dia** (marmitaria).
- Disponibilidade em tempo real: item esgotado some ou aparece "indisponível" (manual ou por estoque).
- Pausar loja / pausar delivery / "tempo estimado" ajustável no painel (ex.: 40–50 min hoje).
- Pedido mínimo, agendamento de pedido (para mais tarde/outro dia), observações por item e por pedido.
- Identificação rápida por celular + código (cliente recorrente tem endereço salvo).
- Pagamento: online (Pix, cartão) ou **na entrega** (dinheiro com troco para, cartão na maquininha, Pix na entrega).
- Cupons, fidelidade (cartão de selos/cashback do CRM), "peça de novo".
- Acompanhamento do pedido em tempo real (recebido → em preparo → saiu para entrega → entregue) com previsão.
- Avaliação pós-pedido (NPS).

**Regras**
- RN-FOOD-01: Preço do item = base (ou tamanho) + soma dos complementos pagos; pizza conforme regra configurada; arredondamento a cada item.
- RN-FOOD-02: Loja fora do horário não aceita pedido imediato; aceita agendado se habilitado.
- RN-FOOD-03: Pedido online pode exigir **aceite manual** (padrão) ou ser aceito automaticamente; sem aceite em X min → alerta sonoro, depois notificação ao dono.
- RN-FOOD-04: Pedido novo toca **alerta sonoro contínuo** no painel de pedidos até alguém aceitar.

## 4. Delivery

- **Áreas de entrega**: por bairro (lista), por raio em km a partir da unidade (faixas com preço) ou por polígono desenhado no mapa; taxa, pedido mínimo e tempo por área; fora da área → só retirada.
- Endereço com CEP + número + complemento + referência; geocodificação para cálculo por raio.
- **Entregadores** (próprios): cadastro, app simples (PWA) com lista de entregas, rota no Google Maps/Waze, "saí/entreguei", recebimento na entrega, acerto de caixa do entregador (taxas e valores recebidos em dinheiro).
- Agrupamento de entregas próximas (sugestão).
- 🔵 Futuro: integração iFood/99Food/aiqfome (pedidos entrando no painel), entregadores sob demanda (Lalamove, Uber Direct, Loggi).

## 5. Salão: mesas, comandas e garçom

**Agregados:** `DiningArea` (salão, varanda) · `Table` (número, lugares, área, status: livre/ocupada/aguardando conta/reservada, QR exclusivo) · `Tab` (comanda: mesa ou número/cartão/pulseira individual, cliente opcional, garçom, pessoas, itens lançados, status) · `TableReservation` (🔵 via agendamento de recursos).

**Funcionalidades**
- **Mapa de mesas** (grade visual por área, cores por status, tempo desde a abertura).
- **App do garçom** (PWA no celular): login com PIN, abrir mesa/comanda, lançar itens com complementos (mesma UI do cardápio, otimizada para velocidade e com busca por código), observação ("sem cebola"), **enviar para a cozinha**, transferir itens/mesa, juntar mesas, pedir a conta.
- **QR Code na mesa**: cliente faz o pedido pelo celular; pedido entra na comanda da mesa (com aprovação do garçom configurável); "chamar garçom" e "pedir a conta".
- **Fechamento da conta**: taxa de serviço (10%, opcional por pessoa), couvert, consumação mínima, **dividir conta** (por pessoa igual, por itens, valores livres), pagamentos múltiplos, pré-conta impressa, Pix na mesa (QR na tela do garçom).
- Rodízio: preço por pessoa (adulto/criança) + itens não inclusos.
- Comanda individual (bares/baladas): cartão numerado ou pulseira, consumo por pessoa, fechamento na saída.
- Fila de espera com aviso por WhatsApp ("sua mesa está pronta").

**Regras**
- RN-FOOD-05: Item enviado à cozinha só é cancelado por quem tem permissão, com motivo, e gera aviso de cancelamento na praça.
- RN-FOOD-06: Mesa não fecha com saldo em aberto; pagamento parcial reduz o saldo.
- RN-FOOD-07: Taxa de serviço é opcional para o cliente (pode ser removida no fechamento, registrada).
- RN-FOOD-08: Fechamento gera `Order` do núcleo (canal `Table`) → pagamento → NFC-e.

## 6. Cozinha (KDS) e impressão

- **Praças de produção** (`ProductionStation`): cozinha, chapa, forno de pizza, bar, sobremesas, montagem. Cada item/categoria é roteado para uma ou mais praças.
- **KDS** (tela em TV/tablet): cards por pedido com itens da praça, complementos destacados, observações em vermelho, tempo decorrido com cores (verde < 10 min, amarelo, vermelho > 20 min — configurável), toque para "iniciado" e "pronto" (por item ou pedido), **tela de expedição** que consolida as praças, som de novo pedido, modo escuro.
- **Painel de senhas** (TV para o cliente): "Preparando" / "Pronto — retire" (fast food, praça de alimentação, food truck).
- **Impressão** via MAWI Print Agent (ESC/POS): comanda de cozinha por praça (fonte grande, sem preços), via do entregador (endereço, troco, QR do mapa), pré-conta, cupom/DANFE NFC-e, reimpressão. Modelos editáveis (largura 58/80 mm).
- Funciona com **KDS, impressão ou ambos** por praça.

## 7. Encomendas (bolos, salgados, festas)

- Produto com **antecedência mínima** (ex.: bolo 48 h), datas/horários de retirada ou entrega disponíveis, capacidade de produção por dia (limite de encomendas).
- Personalização (sabor, recheio, cobertura, tema, texto do bolo, foto de referência).
- **Sinal obrigatório** (% via Pix) e saldo na retirada.
- Agenda de produção (lista por dia com itens e quantidades a produzir) e etiqueta de encomenda.
- Lembrete ao cliente na véspera.

## 8. Ficha técnica e CMV

- `Recipe` por item/variante/tamanho: insumos (itens do tipo `Ingredient` com unidade e custo), quantidade, perda %, rendimento.
- Complementos também podem ter ficha (bacon extra = 30 g de bacon).
- **CMV teórico** por prato (custo × preço → margem %) e relatório de CMV do período.
- Baixa automática dos insumos na venda (RN-INV-05); compras e inventário de insumos pelo módulo de estoque.

## 9. Endpoints principais
Público: `GET /public/menu` (cardápio completo com disponibilidade, otimizado e cacheado) · `POST /public/menu/orders` · `GET /public/menu/orders/{token}` · `POST /public/tables/{qrToken}/orders` · `POST /public/tables/{qrToken}/call-waiter` · `POST /public/delivery/fee` (endereço → taxa e tempo).
Backoffice/apps: `/foodservice/settings` (horários, tempos, aceite) · `/foodservice/areas` · `/foodservice/tables` · `/foodservice/tabs` (+ `/items`, `/send-to-kitchen`, `/transfer`, `/split`, `/close`) · `/foodservice/stations` · `/foodservice/kds/tickets` (+ `PATCH /{id}/status`) · `/foodservice/couriers` · `/foodservice/deliveries` · `/foodservice/recipes` · `/foodservice/production-plan?date=`.
Hubs SignalR: `orders` (novo pedido, status), `kitchen` (tickets), `print`.

## 10. Telas
**Backoffice:** Painel de pedidos (kanban: Novos · Em preparo · Prontos · Em entrega · Concluídos, com som, aceite, impressão, atribuir entregador) · Cardápio (itens, complementos, tamanhos de pizza, horários) · Mesas e áreas (editor) · Praças e roteamento · Áreas de entrega (mapa) · Entregadores e acerto · Encomendas e produção do dia · Ficha técnica e CMV · Configurações (tempos, aceite automático, taxa de serviço, impressão).
**Apps (PWA `pos`):** Garçom · KDS · Painel de senhas · Entregador.
**Público:** cardápio, produto com complementos/pizza, carrinho, checkout, acompanhamento, pedido na mesa.

## 11. Critérios de aceite
- CA-FOOD-01: Pizza grande meio Calabresa (R$ 50) / meio Camarão (R$ 70) com regra "maior valor" custa R$ 70 + borda.
- CA-FOOD-02: Complemento "Escolha 2 molhos" com mín 1 / máx 2 impede adicionar ao carrinho com 0 ou 3.
- CA-FOOD-03: Pedido delivery pago via Pix aparece em "Novos" com som em até 3 s após o pagamento; ao aceitar, imprime comanda na cozinha e na bebidas (praças distintas) com os itens de cada uma.
- CA-FOOD-04: Mesa 12 com R$ 180 dividida igualmente por 3, com taxa de 10%, gera 3 partes de R$ 66,00; com 2 pagas, a mesa mostra saldo de R$ 66,00.
- CA-FOOD-05: Garçom sem internet por 2 min continua lançando itens; ao reconectar, itens vão à cozinha sem duplicar.
- CA-FOOD-06: Endereço a 4,2 km com faixas "0–3 km R$ 5; 3–6 km R$ 8" cobra R$ 8 e tempo da faixa.
- CA-FOOD-07: Bolo com antecedência de 48 h não aparece com data de amanhã para retirada.

## 12. Histórico de decisões
- **2026-11-28 (sessão automática, F5)** — implementado conforme autorização do dono do produto, com estas decisões onde a spec não detalhava:
  - **Tamanhos de pizza = variações do item** (ex.: atributo "Tamanho": Broto, Grande). O grupo de sabores é um `ModifierGroup` do tipo `PizzaFlavors`, com preço do sabor por tamanho e nº máximo de sabores por tamanho (teto de 4). Regras de preço: "maior valor" (padrão) ou "média" (equivale à proporcional para frações iguais).
  - **Combos**: usam o item `Kit` do núcleo + grupo de complementos "à escolha" (opções ligadas a itens). Sem tela própria nesta fase.
  - **Cardápio por horário**: `MenuPeriod` com dias, início/fim e categorias. Categoria sem período aparece sempre; categoria com período só aparece (e só pode ser pedida) dentro dele.
  - **Áreas de entrega**: prioridade bairro → polígono → faixa de raio (a de menor raio que cobre a distância). Fora de todas → só retirada. A geocodificação fica atrás de `IGeocoder`; nesta fase só existe a implementação **simulada** (ponto determinístico a partir do CEP e número, sem chamar serviço externo). Produção precisa de um adaptador de mapas.
  - **Pedido do cardápio** cria o `Order` de Vendas no canal `Menu` (preço, promoções e cupom do canal "menu" recalculados em Vendas); a taxa de entrega é a da área calculada no servidor. Pix online entra em "Novos" só após a confirmação do PSP; pagamento na entrega entra direto. Pagamento na entrega é registrado em Vendas ao concluir.
  - **Rotas públicas**: `GET /public/menu`, `POST /public/menu/orders/preview` (resumo calculado no servidor), `POST /public/menu/orders`, `GET /public/menu/orders/{token}` e `POST /public/delivery/fee`. Empresa sempre pelo domínio.
  - **Alerta de pedido não aceito (RN-FOOD-03)**: índice global `foodservice.pending_acceptances` (sem RLS, só ids e horário — mesmo padrão da ADR-008) lido por um serviço a cada 20 s; avisa no painel (`order.unaccepted`) e por WhatsApp/e-mail configurados.
  - **Acompanhamento público**: por consulta periódica (o hub SignalR exige login); o token do link tem 128 bits aleatórios.
  - **Acerto do entregador**: o entregador fica com as taxas de entrega e devolve o dinheiro recebido em espécie (saldo = dinheiro − taxas).
