# 32 — Agendamento (`scheduling`)

Status: Rascunho v0.1 · 2026-11-24

## 1. Objetivo
Agenda única para qualquer negócio que vende **tempo**: beleza, estética, saúde, pet (banho e tosa),
estética automotiva, quadras, estúdios, aulas e visitas técnicas. O agendamento usa serviços do
catálogo, clientes e ativos do núcleo, e gera vendas, pagamentos e comissões no núcleo.

## 2. Conceitos

| Conceito | Descrição | Exemplos |
|---|---|---|
| **Serviço agendável** | Item de catálogo tipo `Service` com duração, *buffer*, preço e regras | Corte masculino 30 min; Limpeza de pele 60 min; Banho cão porte G 90 min |
| **Profissional** (`Professional`) | Pessoa que executa; pode ser ou não usuário do sistema | Barbeiro, dentista, tosador, técnico, instrutor |
| **Recurso** (`Resource`) | Coisa necessária e limitada | Sala 2, maca, máquina de laser, quadra 1, box de lavagem, veículo da autoescola |
| **Agenda** (`Schedule`) | Disponibilidade semanal + exceções (folgas, férias, feriados, bloqueios) por profissional/recurso | Seg–Sex 9h–18h, almoço 12h–13h |
| **Agendamento** (`Appointment`) | Cliente + ativo (opcional) + 1..N serviços + profissional(is) + recurso(s) + horário | Corte + barba com João às 14h |
| **Turma/aula coletiva** (`ClassSession`) | Horário com capacidade N | Pilates 7h (6 vagas), aula de beach tennis |
| **Pacote** (`ServicePackage`) | Venda antecipada de N sessões | 10 sessões de laser; 4 banhos/mês |

## 3. Funcionalidades

**Agenda interna (backoffice e app do profissional)**
- Visões: dia (colunas por profissional/recurso), semana, mês, lista; no celular, **dia por profissional com troca por abas**.
- Criar agendamento em 3 toques: horário → cliente (busca ou cadastro rápido) → serviço(s). Arrastar para remarcar/trocar profissional (desktop); toque longo no celular.
- Múltiplos serviços em sequência (corte → barba) com profissionais diferentes.
- **Encaixe** (sobreposição permitida com permissão) e bloqueios de horário.
- Status: `Scheduled → Confirmed → CheckedIn (chegou) → InService → Completed` · `Canceled` · `NoShow`.
- Check-in, início e conclusão; ao concluir → gera **venda** (comanda de atendimento) com serviços + produtos usados/vendidos → pagamento no PDV ou link.
- Agendamento **recorrente** (toda terça 10h por 10 semanas; psicologia/fisioterapia).
- **Lista de espera**: cliente quer horário mais cedo → avisado automaticamente se abrir vaga.
- Atendimento a domicílio: endereço do cliente + tempo de deslocamento como *buffer*.
- Cor por serviço/status, observações internas, ficha do cliente lateral.

**Agendamento online (público, pelo `storefront`)**
- Página `/agendar` (ou link direto do profissional/serviço): serviço → profissional ("qualquer um" disponível) → data → horário → identificação (celular + código) → confirmação.
- Slots calculados em tempo real considerando duração + buffer + agendas + recursos + antecedência mínima + janela máxima (ex.: até 30 dias).
- **Sinal/pagamento antecipado** via Pix (obrigatório por serviço ou para clientes com histórico de falta).
- Política de cancelamento/remarcação (ex.: até 4 h antes, grátis; depois, perde o sinal).
- Cliente vê, remarca e cancela pelo link da confirmação.
- Botão "Agendar" para Instagram/Google (Reserve com o Google 🔵).

**Confirmações e lembretes (via `notifications`)**
- Confirmação imediata; lembrete 24 h antes com botões "Confirmar"/"Remarcar" (WhatsApp interativo); lembrete 2 h antes.
- Não confirmou até X horas → alerta para a recepção.
- Pós-atendimento: NPS + sugestão de retorno (RN-CRM-05).

**Pacotes e assinaturas**
- Venda de pacote (pagamento único ou parcelado) gera **saldo de sessões** por cliente com validade.
- Ao concluir um agendamento coberto pelo pacote, consome 1 sessão (sem cobrança).
- 🔵 Assinatura mensal (clube da barbearia: cortes ilimitados) depende do módulo Recorrência.

**Comissões**
- Regra por profissional × serviço (% ou valor fixo), descontando ou não taxas e produtos usados.
- Comissão de venda de produto pelo profissional.
- Fechamento por período com extrato do profissional (no app dele) → gera conta a pagar.

**Fichas e anamnese**
- Formulários configuráveis (`FormTemplate`: perguntas texto/sim-não/escolha/escala/assinatura/foto) vinculados a serviços: anamnese de estética, termo de tatuagem, ficha de avaliação física, questionário pet.
- Preenchimento pelo cliente antes do atendimento (link) ou pela equipe; assinatura digital simples.
- **Evolução/registro de atendimento** (texto + fotos antes/depois) por agendamento, visível só a quem tem permissão.
- Saúde: dados marcados como **sensíveis** (criptografia em coluna, acesso auditado, consentimento específico). Não é prontuário eletrônico certificado (ver [00 §7](00-visao-produto.md)).

**Turmas/aulas coletivas**
- Grade semanal de aulas com capacidade, instrutor e recurso; reserva de vaga pelo cliente; check-in; lista de espera da aula.
- Controle de créditos de aula por pacote. (Planos/mensalidades completos: 🔵 módulo Turmas + Recorrência.)

## 4. Agregados
`Professional` · `Resource` · `Schedule` (+ `ScheduleException`) · `BookableService` (projeção do serviço do catálogo com regras de agenda: duração por profissional, recursos exigidos, antecedência, sinal, cancelamento) · `Appointment` (+ `AppointmentService`, `AppointmentStatusHistory`) · `RecurringSeries` · `WaitlistEntry` · `ClassSession` (+ `ClassBooking`) · `ServicePackage` (+ `PackageBalance`, `PackageUsage`) · `FormTemplate` (+ `FormResponse`) · `ServiceRecord` (evolução).

## 5. Regras de negócio
- RN-SCH-01: Um profissional não tem dois agendamentos sobrepostos (exceto encaixe autorizado); um recurso não excede sua capacidade.
- RN-SCH-02: **Concorrência**: duas pessoas não reservam o mesmo slot online (reserva com *lock* otimista + restrição no banco: `EXCLUDE USING gist` em `tstzrange` por profissional/recurso).
- RN-SCH-03: Slot exibido online = disponibilidade − agendamentos − bloqueios − buffers, respeitando horário da unidade e fuso.
- RN-SCH-04: Reserva online com sinal fica **pendente por 15 min** aguardando Pix; expira e libera o slot.
- RN-SCH-05: No-show marcado manualmente ou automaticamente (X min após o horário sem check-in, se configurado); 2 no-shows → sinal obrigatório para o cliente (configurável).
- RN-SCH-06: Duração pode variar por profissional (júnior 45 min, sênior 30 min) e por porte do pet/tamanho do veículo (variação do serviço).
- RN-SCH-07: Cancelamento dentro da política devolve o sinal como crédito ou estorno (configurável).

## 6. Endpoints
Backoffice: `/scheduling/professionals` · `/scheduling/resources` · `/scheduling/schedules` (+ `/exceptions`) · `/scheduling/appointments` (+ `/reschedule`, `/status`, `/check-in`, `/complete`, `/cancel`, `/no-show`) · `GET /scheduling/calendar?from=&to=&professionalIds=&resourceIds=` · `/scheduling/recurring-series` · `/scheduling/waitlist` · `/scheduling/classes` (+ `/bookings`) · `/scheduling/packages` (+ `/balances`) · `/scheduling/forms` (+ `/responses`) · `/scheduling/records`.
Público: `GET /public/booking/services` · `GET /public/booking/professionals?serviceId=` · `GET /public/booking/slots?serviceIds=&professionalId=&date=` · `POST /public/booking/appointments` · `GET/PATCH /public/booking/appointments/{token}` · `POST /public/forms/{token}`.

## 7. Telas
**Backoffice:** Agenda (dia/semana/mês/lista) · Novo agendamento (drawer) · Detalhe do agendamento (cliente, ativo, serviços, ficha, pagamento, histórico) · Profissionais (dados, serviços, agenda, comissão) · Recursos · Horários e bloqueios · Turmas · Pacotes · Formulários/anamnese · Lista de espera · Comissões · Configurações (antecedência, política de cancelamento, sinal, lembretes).
**App do profissional (PWA):** minha agenda, próximos atendimentos, ficha do cliente, registrar evolução e fotos, minhas comissões.
**Público:** fluxo de agendamento, minha reserva (remarcar/cancelar), formulário pré-atendimento.

## 8. Critérios de aceite
- CA-SCH-01: Serviço de 30 min + buffer de 10 min, agenda 9h–12h, grade de slots a cada 10 min, agendamento existente 10h–10h30 (também com buffer de 10 min): os slots exibidos são 9h00, 9h10, 9h20 e de 10h40 até 11h20. Os slots 9h30–10h30 e 11h30 em diante não aparecem.
- CA-SCH-02: Dois clientes tentando o mesmo slot ao mesmo tempo: um confirma e o outro recebe "horário acabou de ser reservado" com sugestões.
- CA-SCH-03: Reserva com sinal não paga em 15 min é cancelada e o slot volta a aparecer.
- CA-SCH-04: Concluir agendamento de cliente com pacote de 10 sessões (3 usadas) consome 1 (saldo 6) e não gera cobrança.
- CA-SCH-05: Cliente responde "Confirmar" no lembrete de WhatsApp → status muda para `Confirmed` na agenda em tempo real.
- CA-SCH-06: Barbeiro com 40% de comissão em corte de R$ 50 concluído e pago gera R$ 20 no extrato do período.

## Histórico de decisões (sessão de 29/11/2026)
- **Variação de serviço (RN-SCH-06)**: o catálogo passa a aceitar grade de variações em itens do tipo Serviço (antes só produtos); kits continuam sem grade. A duração por variação fica no serviço agendável (`variantDurations`) e vale antes da duração por profissional; o preço vem da variação no catálogo e a venda da conclusão leva a variação.
- **Dados sensíveis (F9-BE-10)**: respostas de ficha e evolução sempre cifradas em coluna (AES-GCM, contexto = empresa); leitura só com `scheduling.records.read` e sempre auditada; o link público só preenche.
- **App do profissional (F9-FE-07)**: implementado como página "Minha agenda" do painel (mobile-first) com rotas `/scheduling/me`; PWA separado fica para depois.
- **Lembretes (F9-BE-09)**: disparo pelo painel até existir job por empresa no Worker; provedor de WhatsApp simulado.
