# 21 — CRM (`crm`)

Status: Implementada v1.0 · 2026-11-30

## 1. Objetivo
Transformar o cadastro de clientes (núcleo `customers`) em **relacionamento e receita recorrente**:
saber quem é o cliente, o que ele comprou, quando volta, e agir (lembrar, oferecer, fidelizar, vender consultivamente).

Dois usos distintos, mesmo módulo:
- **CRM de relacionamento** (varejo, alimentação, beleza, saúde): segmentação, campanhas, fidelidade, retorno, NPS.
- **CRM de vendas consultivas** (energia solar, móveis planejados, imobiliárias, agências, veículos, serviços em campo): funil de oportunidades, propostas, tarefas e follow-up.

## 2. Agregados

| Agregado | Conteúdo |
|---|---|
| `Pipeline` | Nome ("Vendas solar"), etapas ordenadas (`Stage`: nome, probabilidade %, SLA em dias, cor), motivos de perda |
| `Deal` (oportunidade) | Cliente/contato, título, valor estimado, etapa, responsável, origem, previsão de fechamento, produtos/serviços de interesse, propostas vinculadas, status `Open/Won/Lost`, motivo de perda, campos personalizados |
| `Lead` | Contato ainda não qualificado (formulário do site, WhatsApp, Instagram, indicação); converte em Cliente + Deal |
| `Activity` | Tarefa, ligação, reunião, visita, WhatsApp, nota, e-mail — com data, responsável, vínculo (cliente/deal/OS), lembrete, conclusão |
| `Segment` | Filtro salvo dinâmico (ex.: "compraram > 3 vezes, ticket > R$ 200, inativos há 60 dias, aniversariantes do mês, tag VIP") |
| `Campaign` | Segmento + canal (WhatsApp/e-mail/SMS) + modelo + agendamento + cupom opcional; métricas (enviados, entregues, lidos, convertidos, receita atribuída) |
| `Automation` (fase 2) | Gatilho (evento ou data) → condição → ação (mensagem, tarefa, tag, cupom). Ex.: "7 dias após a 1ª compra, enviar cupom de 10%" |
| `LoyaltyProgram` | Tipo: **pontos** ou **cashback**; regra de acúmulo (R$ 1 = 1 ponto / 5% de cashback), validade, resgate mínimo, categorias excluídas |
| `LoyaltyLedger` | Lançamentos de crédito/débito/expiração por cliente |
| `StampCard` | Cartão fidelidade digital ("10 cortes = 1 grátis", "9 açaís = 1 grátis") |
| `Survey/NPS` | Pesquisa pós-atendimento (0–10 + comentário), enviada X horas após pedido/agendamento/OS |
| `Referral` (fase 2) | Indique e ganhe: código por cliente, recompensa para os dois |

## 3. Regras de negócio

- RN-CRM-01: **Cliente 360**: a ficha mostra linha do tempo unificada (pedidos, agendamentos, OS, pagamentos, mensagens, atividades, NPS, pontos).
- RN-CRM-02: Indicadores calculados por cliente: total gasto, nº de compras, ticket médio, primeira/última compra, frequência média, **RFM** (recência, frequência, valor) → classificação automática (Campeão, Fiel, Em risco, Perdido, Novo).
- RN-CRM-03: Campanhas respeitam consentimento (RN-CUS-04), horário de silêncio e limite de frequência (máx. 1 marketing a cada 3 dias por cliente, configurável).
- RN-CRM-04: Cashback é gerado só quando o pedido está **pago e não devolvido**; devolução estorna os pontos.
- RN-CRM-05: Retorno sugerido: serviço com "retorno em X dias" (sobrancelha 20 dias, revisão 10.000 km/6 meses, vacina anual) gera lembrete e oportunidade de reagendamento.
- RN-CRM-06: Deal ganho pode gerar automaticamente: pedido, orçamento, OS ou contrato (conforme o perfil).
- RN-CRM-07: Atividade vencida aparece no painel do responsável e gera notificação.
- RN-CRM-08: Leads de formulários públicos têm proteção anti-spam (honeypot + rate limit + captcha invisível do provedor de CDN).

## 4. Casos de uso
1. Ver ficha 360 do cliente e registrar atividade.
2. Criar e mover oportunidades no **kanban** do funil (arrastar entre etapas).
3. Criar proposta a partir do deal (usa `Quote` do núcleo) e enviar por WhatsApp com link de aceite.
4. Criar segmento com construtor de filtros e ver contagem em tempo real.
5. Disparar campanha para um segmento com cupom exclusivo e medir conversão.
6. Configurar programa de cashback/pontos/cartão de selos; cliente consulta saldo no link público ou na loja.
7. Enviar NPS automaticamente e ver painel de NPS (promotores/neutros/detratores, comentários).
8. Lista "Para hoje": aniversariantes, retornos sugeridos, clientes em risco, tarefas.
9. Captura de leads: formulário embutível, link de WhatsApp com UTM, importação.

## 5. Endpoints
`/crm/pipelines` · `/crm/deals` (+ `PATCH /{id}/stage`, `/win`, `/lose`) · `/crm/leads` (+ `/convert`) · `/crm/activities` · `/crm/segments` (+ `POST /preview`) · `/crm/campaigns` (+ `/schedule`, `/metrics`) · `/crm/loyalty/program` · `/crm/loyalty/{customerId}/ledger` · `/crm/stamp-cards` · `/crm/surveys` · `GET /crm/today` · Público: `POST /public/leads`, `GET /public/loyalty/{token}`, `POST /public/surveys/{token}`.

## 6. Telas
- **Hoje** (painel do vendedor/dono): tarefas, aniversariantes, retornos, clientes em risco.
- **Funil** (kanban, no celular vira lista agrupada por etapa com troca de etapa por menu).
- **Detalhe do deal** (valor, etapa, atividades, propostas, histórico).
- **Leads** (caixa de entrada).
- **Segmentos** (construtor de filtros com contagem).
- **Campanhas** (assistente: público → mensagem → oferta → agendar → revisar).
- **Fidelidade** (configuração + extrato por cliente).
- **NPS** (painel + respostas).

## 7. Critérios de aceite
- CA-CRM-01: Cliente com última compra há 75 dias, média de intervalo de 30 dias e 6 compras é classificado como "Em risco".
- CA-CRM-02: Campanha para segmento de 500 clientes, sendo 120 sem consentimento de WhatsApp, envia 380 mensagens e mostra os 120 excluídos com o motivo.
- CA-CRM-03: Pedido de R$ 200 pago com cashback de 5% credita R$ 10; devolução total estorna R$ 10.
- CA-CRM-04: Mover deal para "Ganho" com ação "Gerar OS" cria uma OS com cliente e itens do deal.

## Histórico de decisões (sessão de 30/11/2026)
- **Rotinas**: indicadores/RFM (6 h), campanhas agendadas (5 min), NPS (10 min) e vencimento de saldo (12 h) rodam no Worker pelo executor de rotinas por empresa (`ITenantRoutine`); na API local só com `Jobs:Enabled=true`.
- **RFM (CA-CRM-01)**: "Em risco" quando a recência passa de 2× o intervalo médio; "Perdido" a partir de 4× ou mais de 365 dias; "Campeão" exige 5+ compras e gasto no top 20%.
- **Anti-spam do formulário público (F11-BE-08)**: honeypot e limite de 3 contatos por telefone/e-mail em 24 h. Captcha não foi incluído nesta versão.
- **Fidelidade**: resgate vira crédito na loja do núcleo de vendas; devolução estorna pontos/cashback proporcionalmente (CA-CRM-03). O estorno de selos em devoluções fica para depois.
- **Atividades vencidas** aparecem na lista "Hoje"; notificação ativa (push/WhatsApp) ao vendedor fica para depois.
- **Automações (régua de relacionamento) e indicação (referral)** — fase 2, não implementadas.
- **Ações ao ganhar (CA-CRM-04)**: "Gerar OS" abre OS com cliente e itens do deal; "Gerar orçamento" cria orçamento no núcleo de vendas.
