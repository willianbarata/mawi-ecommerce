# Empresas de demonstração (dados fictícios)

Para vídeos, apresentações e testes manuais. **Ambiente local apenas**: os acessos abaixo são de teste.

## Como criar
Com a infraestrutura, as migrações e a API rodando (ver `docs/RELATORIO-NOITE.md`):

```powershell
node infra/scripts/demo/seed-demo.mjs
```

Rodar de novo não duplica: uma empresa que já tem itens é pulada.

## Acessos (senha de todos: `Demo@2026`)

Painel: http://localhost:3000/login

| Empresa | Perfil | Login do proprietário | Equipe (mesma senha) |
|---|---|---|---|
| **Pizzaria Bella Napoli** | Alimentação | `demo.pizzaria@mawi.test` | `carla.caixa@mawi.test` (caixa), `rafael.garcom@mawi.test` (garçom), `lucia.cozinha@mawi.test` (cozinha), `marcos.entrega@mawi.test` (entregador) |
| **Moda Urbana Store** | Varejo | `demo.modaurbana@mawi.test` | `thiago.vendas@mawi.test` (atendente), `patricia.caixa@mawi.test` (caixa), `lucas.estoque@mawi.test` (gerente) |
| **Barbearia Navalha de Ouro** | Beleza e bem-estar | `demo.barbearia@mawi.test` | `ana.recepcao@mawi.test` (recepção), `diego.barbeiro@mawi.test` (profissional) |
| **Studio Equilíbrio Pilates** | Beleza e bem-estar | `demo.pilates@mawi.test` | — |
| **Pet Shop Patas & Cia** | Beleza e bem-estar | `demo.petshop@mawi.test` | — |
| **Assistência TecFix** | Oficinas e assistência técnica | `demo.assistencia@mawi.test` | `bruno.balcao@mawi.test` (atendente), `tiago.tecnico@mawi.test` (técnico de campo) |

## Lojas virtuais (vitrine pública)
Com o app da loja rodando (`node frontend/apps/storefront/node_modules/next/dist/bin/next dev frontend/apps/storefront --port 3001`):

- Pizzaria: http://bellanapoli.localhost:3001
- Moda Urbana: http://modaurbana.localhost:3001

Cada loja tem tema próprio, banners, vitrine de produtos com preço promocional, categorias, busca, página do produto com grade (tamanho × cor e estoque por variação), FAQ, botão do WhatsApp e as políticas (privacidade/LGPD, trocas/CDC). Também dá para **comprar de ponta a ponta**: carrinho, checkout com frete por CEP (regras de entrega já cadastradas), cupom e pagamento por **Pix** (QR Code do PSP de testes) ou **pelo WhatsApp da loja**. Para o vídeo, depois de fazer o pedido com Pix, abra o pedido no painel → **Cobrar no Pix** → **Simular pagamento (teste)**: a página de obrigado da loja muda sozinha para "Pagamento confirmado".

Frete de demonstração: Pizzaria — retirada no balcão (grátis) e entrega na região (CEP 01000-000 a 05999-999, R$ 8). Moda Urbana — PAC R$ 15,90, Sedex R$ 24,90, grátis acima de R$ 299 e retirada na loja.

## O que cada uma tem

### Pizzaria Bella Napoli
- Aparência vermelha e verde, fonte Poppins e a terminologia de alimentação ("Cardápio").
- 6 categorias e 30 itens com foto: 8 pizzas salgadas, 3 doces, 6 bebidas (com código de barras), 3 porções, 3 sobremesas e o combo "Combo Família" (kit).
- 3 grupos de complementos: tipo de massa (obrigatório), borda recheada e adicionais (pode repetir).
- Insumos com estoque, lote e validade: o molho vence em 4 dias, então aparece nos alertas.
- Estoque de bebidas e 2 fornecedores.
- Promoções "Terça da Pizza — 20% off" e "Happy hour: leve 3 cervejas, pague 2" (quinta e sexta, das 18h às 21h).
- 10 clientes com endereço, etiquetas (vip, delivery) e consentimento de marketing.

### Moda Urbana Store
- Aparência grafite e âmbar.
- 6 categorias e 12 produtos com 2 fotos cada. 7 deles têm **grade** (tamanho × cor ou numeração), somando ~90 variações com SKU derivado.
- Estoque em 2 locais (Loja e Depósito) por variação. Acessórios com código de barras EAN.
- Promoções "Leve 3 camisetas, pague 2" e "Black Friday — 30% em tênis" (loja online).
- Tabela de preço "Revenda (atacado)" para clientes com a etiqueta `revenda`, com preço por quantidade.
- 10 clientes, entre eles 2 lojistas de revenda (pessoa jurídica).

### Pedidos (as duas empresas)
- Pizzaria: 8 pedidos. Tem entrega já concluída e paga em dinheiro com troco, um em preparo pago por Pix, um pronto pago no cartão (Mesa 7), um confirmado ainda a receber, um pedido de empresa no fiado com 10% de desconto, um cancelado e um recebido aguardando.
- Loja: 5 pedidos. Vendas de balcão concluídas, um envio por transportadora com frete, um lojista com pagamento parcial e um cancelado.
- O estoque das bebidas e dos acessórios já reflete as vendas concluídas.

### Cupons
- Pizzaria: `PRIMEIRAPIZZA` (15% na 1ª compra, até R$ 20), `FRETEGRATIS` (acima de R$ 80) e `NAPOLI10` (R$ 10 acima de R$ 60, 100 usos).
- Loja: `BEMVINDO10` (10% na 1ª compra) e `BLACKFRIDAY` (20% até R$ 100, acima de R$ 150).

## Cardápio digital e delivery (F5) — Pizzaria Bella Napoli
O seed cria: horário aberto o dia todo (para gravar a qualquer hora), pedido mínimo de R$ 30, aceite manual, Pix online, dinheiro (com troco), cartão e Pix na entrega, agendamento até 2 dias; a **Pizza Meio a Meio** com 4 tamanhos (broto 1 sabor, média 2, grande 3, família 4) e 7 sabores com preço por tamanho, cobrada pelo sabor mais caro; a categoria **Almoço executivo** que só aparece de segunda a sexta, das 11h às 15h; 4 áreas de entrega (bairros Bela Vista/Consolação/Cerqueira César R$ 5; até 3 km R$ 6; 3–6 km R$ 9; 6–10 km R$ 14 com mínimo de R$ 60); os entregadores Marcos (com login `marcos.entrega@mawi.test`, papel Entregador) e Bruna; e 3 pedidos no painel (novo em dinheiro com troco, retirada em preparo e um aguardando Pix).

> A distância para as faixas por raio é **simulada** (sem serviço de mapas): o mesmo CEP + número sempre cai no mesmo ponto, a até ~8 km da pizzaria. Bairro cadastrado vale antes do raio.

Roteiro para vídeo:
1. **Cardápio no celular**: http://bellanapoli.localhost:3001/cardapio (ou o botão "Cardápio" no topo da loja). Mostre as abas que acompanham a rolagem, a busca e os selos ("Mais pedido", "Vegano").
2. **Pizza meio a meio**: abra "Pizza Meio a Meio" → escolha **Grande** → marque Calabresa e Camarão: o desenho divide a pizza e o preço é o do sabor mais caro; tente um 4º sabor (bloqueado na grande) e troque para **Família** (libera 4). Escolha a massa (obrigatória) e a borda.
3. **Checkout**: "Ver sacola" → Entrega → CEP `01310-200`, número, bairro "Bela Vista" (taxa R$ 5) ou outro bairro (taxa pela distância) → Dinheiro na entrega com troco para R$ 200 → "Fazer pedido". A página de acompanhamento abre e se atualiza sozinha.
4. **Painel de pedidos**: http://localhost:3000/pedidos (login do proprietário). Clique **Ativar som de novos pedidos**: o alarme toca enquanto houver pedido em "Novos". Aceitar → Pronto → escolher o entregador → Saiu para entrega → Entregue. **Imprimir** abre a comanda de 80 mm. Na página do cliente a linha do tempo acompanha cada passo.
5. **Pix**: faça um pedido com "Pix agora": ele fica em "Aguardando Pix" (faixa acima do quadro) e só entra em "Novos" depois do pagamento — clique em **Simular Pix pago (teste)**.
6. **Recusar/pausar**: Recusar com motivo (o cliente vê o motivo); **Pausar loja** e veja o cardápio avisar que os pedidos estão pausados.
7. **Entregador**: entre com `marcos.entrega@mawi.test` → **Minhas entregas** → Abrir no mapa / Saí / Entreguei (mostra quanto receber e o troco).
8. **Acerto**: painel → Cardápio digital → Entregadores → **Acerto**: dinheiro recebido − taxas = saldo a devolver → Fechar acerto.
9. **Configurações**: Cardápio digital → Configurações (aceite automático, tempos, formas de pagamento, horário), Cardápio por horário, Áreas de entrega (desenho das faixas em volta da pizzaria) e **QR Code** (imprime 4 cartões para mesa/balcão).

## Fiscal em homologação (F6) — as duas empresas
O seed configura o fiscal **só em homologação** com o **provedor simulado** (nenhuma nota vai para a SEFAZ e nada tem valor fiscal): Simples Nacional, SP, inscrição estadual e certificado **de teste** (o da pizzaria "vence" em 25 dias para mostrar o alerta), presets de regras (Simples + CBS/IBS 2026), NFC-e automática no PDV (e no cardápio, na pizzaria) e notas de teste dos pedidos já concluídos — duas delas **rejeitadas** de propósito porque a porção "Calabresa" e o "Combo Família" estão sem NCM.

Roteiro para vídeo:
1. Painel → **Fiscal** (faixa azul de homologação) → aba **Notas**: NFC-e autorizadas e rejeitadas. Abra uma rejeitada: "NCM inexistente no item Calabresa" + **O que fazer**. Vá em Catálogo → Calabresa acebolada → Fiscal → NCM `16010000` → salve → volte e clique **Reenviar**: a nota fica "Autorizada" em segundos (mesmo número).
2. Abra uma autorizada → **Ver DANFE** (com "EMITIDA EM AMBIENTE DE HOMOLOGAÇÃO — SEM VALOR FISCAL") e **Baixar XML** (tpAmb 2, chave de 44 dígitos).
3. **Emissão automática**: faça uma venda (Vendas → Novo pedido, canal PDV) e receba: a NFC-e aparece sozinha no cartão "Notas fiscais do pedido".
4. **Cancelar**: numa NFC-e recente, Cancelar com justificativa (15+ letras). Depois de 30 minutos o botão some e a nota mostra que o prazo acabou (orientação de devolução).
5. **NF-e com CPF/CNPJ e venda mista**: no pedido, **Emitir nota** → NF-e → CPF `111.444.777-35`. Pedido com um serviço gera NF-e + NFS-e ligadas. Na NF-e autorizada, **Carta de correção**.
6. **Contingência**: Fiscal → Configuração → passo 3 → "Simular SEFAZ fora do ar" → venda no PDV → NFC-e "Contingência" (DANFE com aviso). Desligue e clique **Transmitir contingência**.
7. **Configuração**: os 4 passos; o passo 4 mostra o checklist completo e o botão de produção **bloqueado** (provedor simulado). Alerta do certificado vencendo em 24/25 dias.
8. **Regras tributárias**: presets e o **simulador de NCM** (ex.: `22021000`, R$ 100 → CFOP 5102, CSOSN 102, CBS R$ 0,90, IBS R$ 0,10).
9. **Área do contador**: resumo do mês e **Baixar ZIP com XMLs**; "Enviar resumo ao contador" cai em Configurações → Notificações.

## PDV — frente de caixa (F7) — as duas empresas
O seed cria os caixas (**Caixa Balcão** na pizzaria; **Caixa 1** e **Caixa 2 (tablet)** na loja) e define o **PIN de supervisor do dono: `2468`** (autoriza desconto e sangria acima do limite). O app do PDV roda em http://localhost:3002 (`pnpm --filter @mawi/pos dev`) — no computador, no tablet ou no celular.

1. **Parear o aparelho**: painel → **Caixas (PDV)** → "Parear aparelho" no caixa → aparece um código de 6 dígitos (uso único, 10 min). No PDV, entre com o login da operadora de caixa (`carla.caixa@mawi.test` na pizzaria, `patricia.caixa@mawi.test` na loja) e digite o código.
2. **Abrir o caixa**: fundo de troco sugerido (valor do último fechamento) → "Abrir caixa".
3. **Vender com o leitor**: bipe ou digite o código (na loja, os acessórios têm EAN); `3*` + código multiplica; produto com grade (camiseta) abre os tamanhos; digitar parte do nome lista os itens. O total vem do servidor (promoções do canal PDV).
4. **Pagamento**: **F6** ou "Pagar" → Dinheiro com as notas sugeridas (ex.: R$ 50) → troco em destaque → Enter finaliza → "Venda nº X" com a NFC-e de homologação e o troco. Para dividir, lance R$ 60 no Pix e o resto no Crédito (CA-POS-02).
5. **Desconto com autorização**: **F4** → 25% → Pagar → o PDV pede o **PIN do supervisor** → `2468` → a venda sai com o desconto (CA-POS-06).
6. **Venda em espera**: **F8** guarda a venda e libera o caixa; "Em espera" no topo retoma.
7. **Sem internet**: desligue o Wi-Fi (ou "Offline" nas ferramentas do navegador) → o selo fica vermelho, a venda em dinheiro é salva no aparelho ("aguardando internet") → religue e ela sobe sozinha uma única vez (CA-POS-03).
8. **Sangria/suprimento**: menu ☰ → Sangria → acima do limite do caixa pede o PIN do supervisor. O topo avisa quando o dinheiro passa do limite.
9. **Fechamento cego**: menu ☰ → Fechar o caixa → conte por cédula → só depois aparece esperado × contado; falta vira lançamento de **quebra de caixa** no Financeiro (CA-POS-04). No painel, **Caixas (PDV) → Aberturas e fechamentos** mostra o relatório.
10. **Impressão**: o cupom vai para a fila do caixa; "Agente de impressão" no painel gera a chave do agente (o agente Windows ainda não foi construído — os trabalhos ficam na fila, veja `GET /api/v1/agent/jobs/next`).

## Restaurante: salão, cozinha, encomendas e ficha técnica (F8) — Pizzaria Bella Napoli
O seed monta o salão (áreas **Salão** e **Varanda**, mesas 1 a 12 com QR), as praças **Forno** (pizzas, padrão), **Cozinha** (porções e sobremesas) e **Bar** (bebidas, imprime no Caixa Balcão), duas mesas em uso (mesa 3 e mesa 7, que já pediu a conta), as fichas técnicas das pizzas e o **pudim por encomenda** (24 h, até 8 por dia, sinal de 50%). Pedidos feitos pelo QR esperam a aprovação do garçom.

1. **Mapa de mesas**: painel → **Salão**: cores por situação (livre, ocupada, conta pedida), tempo, total e o sino quando o cliente chama o garçom.
2. **Garçom lança**: toque numa mesa livre → pessoas → **Adicionar itens** → pizza com tipo de massa obrigatório, borda e observação → **Enviar para a cozinha**. Sem internet os itens ficam "A enviar" e vão depois, sem duplicar.
3. **Cozinha (KDS)**: painel → **Cozinha (KDS)** numa TV/tablet: cada praça só vê o que é dela; cores pelo tempo (amarelo a partir de 10 min, vermelho a partir de 20); **Iniciar → Pronto**; na **Expedição** (todas as praças) **Entregue**. O bar também sai impresso na fila do Caixa Balcão.
4. **Cancelar item enviado**: na conta, lixeira num item "Na cozinha" → pede o motivo → o card da praça aparece riscado.
5. **Conta e divisão**: **Conta** → dividir em 3 → receber Pix de uma parte, dinheiro de outra → "Falta" diminui; marcar "Cliente não quer pagar o serviço" tira os 10%; **Fechar a conta** gera o pedido (canal Mesa) com NFC-e de homologação.
6. **Transferir / juntar**: **Transferir** itens para outra mesa (ela ganha conta) ou a conta inteira.
7. **QR na mesa**: Salão → **Mesas e áreas** → ícone de QR da mesa → **Imprimir**. Abra o link do QR (http://bellanapoli.localhost:3001/mesa/…) no celular: o cliente vê o que já pediu, pede pelo cardápio, **Chamar o garçom** e **Pedir a conta** — no mapa a mesa fica laranja e o pedido aparece "para aprovar".
8. **Encomendas**: painel → **Produção** → **Encomendas**: **Nova encomenda** (pudim) — datas antes de 24 h são recusadas; **Receber sinal** confirma e a encomenda entra na **Produção do dia**; **Pronta → Entregue** só com o saldo pago. Pela API pública da loja (`/api/v1/public/menu/preorders/options`) aparecem só as datas permitidas.
9. **Ficha técnica e CMV**: **Produção → Ficha técnica e CMV**: custo de cada pizza pelos insumos (muçarela 300 g, farinha com 5% de perda…), CMV % e margem; feche uma mesa com pizza e veja o **CMV do período** e o estoque de muçarela baixar (Estoque).

## Agenda e agendamento online (F9) — Barbearia Navalha de Ouro
O seed cria a barbearia com loja publicada em **http://navalha.localhost:3001** (agendamento em **/agendar**), 5 serviços (corte 30 min + 10 de intervalo; "Corte + barba" com sinal de 30%; pigmentação com sinal de 50%), os barbeiros **Bruno (sênior, 40%)** e **Diego (35%)** com expediente de segunda a sexta (sábado até 14h), clientes agendados nos próximos 3 dias e o **pacote "Clube 10 cortes"** do Carlos Mendes (3 usados).

1. **Agenda do dia**: painel (login da barbearia) → **Agenda**: uma coluna por barbeiro (no celular, abas); toque no card para ver o atendimento.
2. **Novo agendamento em 3 passos**: **Novo agendamento** → serviço → barbeiro (ou qualquer um) → horário livre (a lista já desconta agendamentos e o intervalo) → cliente e celular.
3. **Atendimento**: no card → **Chegou** → **Iniciar** → **Concluir** com Pix/dinheiro: vira venda (canal Agendamento) e lança a comissão do barbeiro (aba **Comissões**: 40% de R$ 50 = R$ 20). Em Profissionais, **Comissão por serviço** define um percentual diferente num serviço (ex.: 50% na pigmentação). Na aba **Comissões**, escolha o barbeiro → **Fechar período**: os lançamentos ficam "Fechada" e a conta a pagar aparece em **Financeiro → Contas a pagar**.
4. **Pacote**: no agendamento do Carlos → **Usar sessão do pacote**: conclui sem cobrar e o saldo cai para 6 (aba **Pacotes**).
5. **Agendamento online**: http://navalha.localhost:3001/agendar → serviço → barbeiro → dia → horário → nome e celular → página "Sua reserva" com **Confirmar presença** (na agenda vira Confirmado) e **Cancelar** (até 4 h antes).
6. **Dois clientes no mesmo horário**: abra o mesmo horário em duas abas e confirme nas duas: só uma reserva; a outra recebe "Esse horário acabou de ser reservado" (o banco impede a sobreposição).
7. **Sinal**: agende online "Corte + barba": a reserva fica **Aguardando sinal** por 15 min; na agenda, **Sinal pago** confirma; se ninguém pagar, ela expira e o horário volta.
7b. **Lembretes**: na agenda, **Enviar lembretes de amanhã** coloca um WhatsApp por agendamento na fila (provedor simulado) com o link da reserva para confirmar ou cancelar; clicar de novo não repete. Em Profissionais → **Folgas e bloqueios**, bloqueie um período e ele some da agenda e do agendamento online.
8. **Lista de espera**: em http://navalha.localhost:3001/agendar escolha um dia sem horários (domingo, ou um dia lotado) → **Me avise se abrir vaga** com nome e celular. No painel, aba **Lista de espera**: o cliente aparece como *Aguardando*; ao cancelar um agendamento desse dia na agenda, vira *Avisado* (mensagem de WhatsApp na fila de notificações, provedor simulado).
9. **Ficha/anamnese (dados sensíveis)**: o serviço "Pigmentação de barba" tem a **Ficha de pigmentação** (aba **Fichas** da Agenda). Agende uma pigmentação online e, na página **Sua reserva**, use **Ficha pré-atendimento** → responda, aceite o consentimento e envie. No painel, abra o agendamento → **Ficha e evolução**: as respostas aparecem (no banco ficam cifradas) e dá para **Registrar evolução**. Cada abertura fica em **Configurações → Auditoria**; o papel Atendente não vê esses dados.
10. **App do profissional**: entre com o usuário do Diego (profissional) → **Minha agenda**: só os atendimentos dele no dia, botões **Chegou**/**Iniciar**, **Ficha e evolução** dos próprios clientes e as comissões do mês. Ele não vê a agenda dos outros nem a recepção. O vínculo usuário ↔ profissional fica em Agenda → Profissionais → **Usuário do app**.
11. **Salas e equipamentos**: a aba **Salas e equipamentos** tem a **Cadeira de pigmentação**, usada pelo serviço "Pigmentação de barba". Como só há uma cadeira, se o Bruno pigmenta às 10h o Diego não tem esse horário para pigmentação (o sistema recusa). Na agenda do dia, **Por sala** mostra a ocupação da cadeira.
12. **A domicílio**: o serviço **Corte em domicílio** (40 min + 30 min de deslocamento) pede o endereço no agendamento online e no painel; o barbeiro fica ocupado até o fim do deslocamento (o próximo horário livre começa 70 min depois). Em **Serviços**, a chave **A domicílio** define o tempo de deslocamento.
13. **Agendamento recorrente**: **Novo agendamento** → escolha o barbeiro → ligue **Repetir** (toda semana, a cada 2 ou 4 semanas; quantas vezes). Os horários que batem com outro agendamento voltam listados como "não agendados".
14. **Configurações** (aba): grade de horários, antecedência mínima, prazo do sinal, cancelamento e faltas para exigir sinal; o link de agendamento online aparece no topo.

## Turmas / aulas coletivas (F9) — Studio Equilíbrio Pilates
O seed cria o studio com loja em **http://pilates.localhost:3001**, a instrutora **Camila**, a **Sala de aparelhos** e a grade de **Pilates em grupo** (seg/qua/sex 7h e ter/qui 18h, 4 semanas, 6 vagas). A primeira aula já está lotada (6 inscritas + 1 na espera) e a Beatriz tem o **Plano 8 aulas**.

1. **Grade**: painel (login do studio) → **Agenda** → aba **Turmas**: aulas da semana com vagas ocupadas e quantos estão na espera; setas trocam de semana. **Nova aula** cria uma aula ou a grade semanal (pula semanas em que a instrutora ou a sala já estão ocupadas).
2. **Lista de chamada**: toque na aula → alunos com situação; **Presença** marca presente e, se o aluno tem pacote, consome 1 crédito (Beatriz: veja a aba **Pacotes**); **Cancelar vaga** passa a vaga para o primeiro da espera, que recebe aviso por WhatsApp (fila de notificações, provedor simulado).
3. **Reserva pelo aluno**: http://pilates.localhost:3001/aulas → próximas aulas com vagas; **Reservar vaga** com nome e celular; aula lotada oferece **Entrar na lista de espera**. Duas pessoas reservando a última vaga ao mesmo tempo: só uma fica com ela, a outra vai para a espera.
4. **Aula ocupa a instrutora**: na aba **Dia** da agenda, os horários de aula da Camila não aparecem para atendimentos avulsos.

## Variação de serviço (porte do pet) — Pet Shop Patas & Cia
Loja em **http://pets.localhost:3001/agendar**: o "Banho e tosa" pede o **porte** (Pequeno R$ 50 / 40 min, Médio R$ 70 / 60 min, Grande R$ 100 / 90 min) antes de mostrar os horários — a agenda reserva a duração do porte e a venda sai com a variação. No painel, Agenda → **Serviços** mostra os minutos por porte (editáveis) e o **Novo agendamento** pede o porte. As variações são criadas no cadastro do item (aba **Variações**, agora liberada para serviços).

## Ordem de serviço (F10) — Assistência TecFix
Painel → **Ordens de serviço**: quadro por etapa com prazo colorido. O seed deixa 4 OS:
1. **OS 1 — Marina (iPhone 11)**: orçamento enviado com opção de tela original (R$ 650) × compatível (R$ 380). O link sai no fim do seed (`http://tecfix.localhost:3001/orcamento/...`; no detalhe da OS, **Copiar link do orçamento**). Pelo link o cliente marca os itens, escolhe uma tela, digita o nome e envia: no painel a OS vira **Aprovada** só com o total do que foi aprovado.
2. **OS 2 — Rodrigo (Galaxy S21)**: aprovada por telefone e em execução, bateria já aplicada (o estoque baixou com movimento da OS). **Concluir** → **Entregar** pede o pagamento e gera a venda.
3. **OS 3 — Júlia (notebook)**: tipo "Balcão rápido" (sem aprovação), concluída — pronta para **Entregar** e receber.
4. **OS 4 — Pedro**: recém-aberta e urgente, para diagnosticar e montar o orçamento (adicione peças e serviços, use "Grupo de opção" para alternativas e **Enviar orçamento**).

**Checklists, contrato e chamado** (seed complementar): checklist de entrada do aparelho (liga, tela, avarias por zona, fotos e assinatura desenhada na tela) e teste de saída — no detalhe da OS, seção **Checklists → Preencher**. Aba **Contratos**: limpeza trimestral do notebook da Júlia (a primeira OS preventiva já gerada). Aba **Configurações**: armazenagem de R$ 5/dia depois de 30 dias e chamados pelo site em **http://tecfix.localhost:3001/chamado**. Na OS em execução, adicionar um item vira **orçamento complementar**; **Iniciar apontamento** conta as horas; depois de entregue, **Abrir OS de garantia**; na entrega, marque **Emitir as notas** (homologação) e informe um CPF para sair NF-e das peças + NFS-e dos serviços.

**Campo e app do técnico**: entre como `tiago.tecnico@mawi.test` → **Minhas OS** (celular): visita de hoje na Rua Augusta com **Abrir no mapa**, **Cheguei (check-in)** (pede a localização do aparelho), checklist com fotos e **Finalizar visita** com assinatura na tela. Sem internet (modo avião), as ações ficam guardadas e sobem sozinhas ao reconectar. No painel: aba **Visitas** (agenda do dia com chegada/saída e link do mapa), **Relatórios** (aprovação, tempo médio, garantia e produção por técnico) e, no detalhe da OS, **Comprovante de entrada** e **Relatório técnico** em PDF e **Enviar arte para aprovação** (o cliente aprova ou pede ajustes em `/arte/...`).

**Nova OS**: busque o cliente por nome, telefone, placa ou IMEI (ex.: `356789`), escolha o aparelho (mostra as OS anteriores) ou cadastre um na hora. Aparelho na garantia de outra OS mostra o alerta no detalhe. Acompanhamento público: **Copiar link de acompanhamento** → `/os/...`.

## CRM (F11)
Painel → **CRM**: **Hoje** (tarefas vencidas, aniversariantes da semana, retornos sugeridos e clientes em risco), **Funil** (kanban: arraste o negócio entre etapas; ao **Ganhar**, escolha "Gerar ordem de serviço" ou "Gerar orçamento"), **Contatos** (formulário do site e WhatsApp, com **Converter** em cliente + negócio), **Segmentos** (filtros com contagem na hora), **Campanhas** (assistente público → mensagem → oferta → agendar → revisar; respeita consentimento, limite de 1 mensagem a cada 3 dias e horário de silêncio, e mostra os excluídos com o motivo), **Fidelidade** (cashback/pontos, cartões de selos e extrato do cliente com resgate como crédito na loja), **NPS** e **Configurações** (funis, silêncio, NPS e retornos sugeridos).
- **Moda Urbana**: cashback de 5% ligado — conclua e receba um pedido de um cliente cadastrado e veja o crédito no extrato (ficha do cliente → aba **Relacionamento**); devolva o pedido e o cashback é estornado. Segmentos e uma campanha em rascunho.
- **Barbearia**: cartão "10 cortes = 1 grátis", retorno sugerido em 21 dias e NPS 2 h depois do atendimento (link `/nps/...` no WhatsApp).
- **TecFix**: contatos novos (um deles pelo site em `http://tecfix.localhost:3001/contato`), negócio no funil e ligação vencida em **Hoje**.
- Saldo do cliente pelo link: na ficha → Relacionamento → **Link do cliente para ver o saldo** (`/fidelidade/...`).
- As rotinas (indicadores, campanhas agendadas, NPS, vencimento de saldo, lembretes da agenda, OS preventivas, avisos de armazenagem) rodam sozinhas no Worker; na API local, ligue com `Jobs__Enabled=true`.

## Vídeos gravados automaticamente
Roteiros em `frontend/e2e/demos/` executam a demonstração num navegador de verdade e gravam a tela (cursor visível e legendas). Precisa da API (5080), do painel em produção (3000) e da vitrine em produção (3001; `next build` + `next start`, sem o indicador do modo dev).

```powershell
cd frontend/e2e
npx playwright test -c demos.config.ts cardapio
node demos/compose.mjs cardapio
```

Demonstrações prontas: `cardapio` (Bella Napoli: pedido no celular → painel → entrega) `agendamento` (Navalha de Ouro: reserva online → confirmação → atendimento → comissão) `loja` (Moda Urbana: busca com sugestões → filtro de cor → grade → frete por CEP → Pix confirmado sozinho) `campanhas` (Moda Urbana: segmento com contagem na hora → campanha com cupom → envio que exclui quem não autorizou o WhatsApp → saldo de cashback no link da cliente; durante a gravação o limite de frequência e o horário de silêncio são desligados e restaurados no fim), `caixa` (Moda Urbana: abertura → leitor e 3* → grade → Pix + dinheiro com troco → NFC-e → fechamento cego; precisa do PDV em produção na porta 3004), `restaurante` (Bella Napoli: pedido pelo QR da mesa → aprovação do garçom → cozinha (KDS) → conta dividida e fechada), `crm` (TecFix: formulário do site → contato → negócio no funil arrastado → ganho gera orçamento → ficha 360) e `ordem-servico` (TecFix: OS pelo IMEI → orçamento com tela original × compatível → aprovação pelo celular → execução → entrega). Troque o nome nos dois comandos.

Sai `frontend/e2e/demos/out/cardapio.mp4` (1920×1080): cliente no celular à esquerda, painel da pizzaria à direita. A cada gravação a cena é limpa (pedidos abertos seguem até "Entregue"; Pix não pago é cancelado) e a cliente fictícia muda. Textos de abertura e rótulos em `demos/scripts.json`.

### Versões narradas (horizontal e vertical)
`node demos/narrate.mjs cardapio` gera `out/cardapio-narrado.mp4` (1920×1080) e `out/cardapio-vertical-narrado.mp4` (1080×1920): gancho animado nos primeiros segundos, narração por passo e encerramento. Textos em `demos/narration.json`. Voz: Google AI Studio (chave em `demos/.env`, `GOOGLE_IA_STUDIO` ou `GOOGLE_API_KEY`; voz `GOOGLE_VOICE`, padrão Charon) ou ElevenLabs (`ELEVENLABS_API_KEY` com permissão de Text to Speech). As falas ficam em cache (`out/voz`). O plano gratuito do Google gera 100 falas por dia no modelo rápido; acima disso use `GOOGLE_TTS_MODEL=gemini-2.5-pro-preview-tts`. `DEMO_TTS=dry` ensaia sem voz.

## Sugestões de roteiro para vídeos
1. **Cadastro e aparência**: Configurações → Aparência (trocar a cor e ver o painel mudar).
2. **Catálogo**: abrir uma pizza (fotos, complementos, dados fiscais) e uma camiseta (grade de variações).
3. **Etiquetas**: Catálogo → Etiquetas → gôndola 60×40 com o "de/por" da Calça Jeans.
4. **Estoque**: saldos por local, alertas de validade (pizzaria) e transferência Loja → Depósito (loja).
5. **Inventário pelo celular** com a câmera lendo o código de barras dos acessórios.
6. **Promoções**: o simulador mostra "leve 3 pague 2" e a tabela de revenda no preço final.
7. **Clientes**: busca por telefone em qualquer formato e importação de planilha com pré-visualização.
9. **Pix**: abra um pedido "A receber" → **Cobrar no Pix** → aparece o QR Code (abre de verdade no app do banco como Pix válido) e o contador → **Simular pagamento (teste)** → "Pagamento confirmado" e o pedido vira **Pago** sozinho. Nenhum dinheiro é movimentado (PSP de testes).
10. **Orçamento**: Vendas → Orçamentos → abrir o da "Exata" → **PDF** (com CNPJ e endereço da pizzaria) → **Converter em pedido**.
12. **Cupom**: no novo pedido, digite `FRETEGRATIS` num pedido de entrega acima de R$ 80 e veja a taxa sumir; tente com valor menor e veja a mensagem do mínimo.
11. **Painel inicial**: "Vendas hoje", ticket médio e pedidos em aberto mudam conforme você conclui e recebe pedidos.
8. **Pedido por telefone**: Vendas → Novo pedido → buscar a cliente "Ana", adicionar pizzas, entrega (o endereço dela vem preenchido), finalizar, receber em dinheiro com troco e avançar até "Concluído".
