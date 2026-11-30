# 34 — Ordem de Serviço (`serviceorders`)

Status: Rascunho v0.1 · 2026-11-24

## 1. Objetivo
Gerir serviços que envolvem **diagnóstico, orçamento, aprovação, execução e entrega**, com peças e mão de obra:
- **Balcão** (P07): oficinas, assistências técnicas, lavanderias, gráficas, costureiras, chaveiros, informática.
- **Campo** (P08): ar-condicionado, energia solar, segurança eletrônica, dedetização, limpeza, manutenção predial e industrial, vidraçaria, marcenaria.

## 2. Conceitos
- `ServiceOrder` (OS): número, tipo de OS, cliente, **ativo(s) do cliente**, local (balcão ou endereço), relato do cliente, prioridade, prazo prometido, responsável/técnicos, etapas, itens (peças + serviços), checklists, fotos/anexos, orçamento, aprovação, garantia, status.
- `ServiceOrderType` (configurável por tenant): "Manutenção corretiva", "Instalação", "Revisão", "Garantia", "Lavagem completa"... com fluxo de etapas, checklist padrão, campos obrigatórios e prazo padrão.
- `Workflow`/`Stage`: etapas configuráveis por tipo (padrão abaixo), exibidas como **kanban**.
- `ChecklistTemplate` / `ChecklistResult`: itens sim/não/NA, texto, número, foto obrigatória, assinatura. Ex.: checklist de entrada do veículo (avarias com marcação no desenho do carro, nível de combustível, km, objetos no veículo), checklist do aparelho (liga? tela? câmera? senha?).
- `Quote` (orçamento da OS): versões, itens, validade, condições, **link público de aprovação**.
- `TimeEntry`: apontamento de horas por técnico (iniciar/pausar/concluir).
- `Warranty`: prazo por serviço/peça (ex.: 90 dias — CDC art. 26), termo, OS de garantia vinculada à original.
- `MaintenanceContract`: cliente, ativos/locais cobertos, periodicidade (mensal, trimestral, PMOC), serviços inclusos, valor recorrente, SLA, vigência → **gera OS preventivas automaticamente**.
- `Visit` (campo): data/janela, equipe, deslocamento, check-in/check-out com geolocalização, assinatura do cliente.

## 3. Fluxo padrão (configurável)

```
Aberta → Em diagnóstico → Orçamento enviado → Aprovada ─→ Em execução → Concluída → Entregue → Fechada
                              │                 │            │  ↘ Aguardando peça ↗
                              └→ Reprovada ──→ (devolução ao cliente / cobra taxa de diagnóstico)
Qualquer etapa → Cancelada (com motivo)
```
Fluxos simplificados por tipo: lava-rápido = `Na fila → Lavando → Pronto → Entregue`; dedetização = `Agendada → Executada → Certificado emitido`.

## 4. Funcionalidades

**Abertura**
- Busca do cliente por nome/telefone/**placa**/**IMEI**/série; cadastro rápido de cliente + ativo na mesma tela.
- Histórico do ativo visível na abertura (OS anteriores, garantias vigentes → alerta "este aparelho está na garantia da OS 1234").
- Relato do cliente (texto/áudio transcrito 🔵), checklist de entrada, fotos (câmera do celular, várias), acessórios deixados, senha do aparelho (criptografada, visível só a técnicos), km/horímetro.
- Prazo prometido e prioridade; técnico responsável.
- **Comprovante de entrada** (impresso térmico/A4 ou WhatsApp) com termos e assinatura do cliente na tela.
- Taxa de diagnóstico/visita (opcional, abatida se aprovar).

**Diagnóstico e orçamento**
- Técnico registra diagnóstico, adiciona **peças** (do estoque, com disponibilidade; ou peça a encomendar com prazo) e **serviços** (tabela de mão de obra, por hora ou valor fixo).
- Orçamento com opções (ex.: "peça original R$ 800" × "peça paralela R$ 450") e itens opcionais que o cliente escolhe.
- Envio por **WhatsApp com link público**: o cliente vê fotos, itens, total e garantia, **aprova/reprova item a item**, assina e opcionalmente paga sinal via Pix.
- Aprovação presencial ou por telefone registrada com quem aprovou.
- Versão do orçamento preservada (alterações geram nova versão; aprovação vale para a versão).

**Execução**
- Kanban de OS por etapa (backoffice) e "Minhas OS" (app do técnico).
- Reserva de peças ao aprovar e **baixa de estoque** ao aplicar (do local da loja ou do estoque do veículo do técnico).
- "Aguardando peça" com pedido de compra/encomenda vinculado e aviso automático quando a peça chega.
- Apontamento de horas por técnico (produtividade e custo real).
- Checklist de saída/teste de qualidade.
- Serviço extra descoberto durante a execução → orçamento complementar para nova aprovação.

**Conclusão e entrega**
- Aviso automático "pronto para retirada" (WhatsApp) com valor a pagar.
- Pagamento (PDV/link/Pix) → **NF-e das peças + NFS-e dos serviços** (RN-FIS-03).
- Termo de entrega com garantia e assinatura.
- Cobrança de armazenagem para aparelhos não retirados após X dias (configurável, com avisos — prática comum em assistências).
- NPS pós-entrega e lembrete de próxima revisão (CRM).

**Serviço em campo (P08)**
- Agenda de visitas por técnico/equipe (integra com o módulo de agendamento: técnicos são profissionais; veículo/equipamento são recursos).
- Roteirização do dia (ordem sugerida por proximidade; abre no Maps/Waze).
- **App do técnico** (PWA, offline): lista do dia, navegação, check-in (geolocalização + hora), checklist, fotos, peças usadas, assinatura do cliente, check-out; sincroniza ao reconectar.
- Relatório técnico em PDF com fotos (ex.: relatório PMOC, certificado de dedetização com produto/lote/validade da garantia, laudo de instalação).
- Chamados do cliente (portal/link ou WhatsApp) → abrem OS com SLA do contrato.

**Contratos de manutenção**
- Geração automática de OS preventivas conforme periodicidade (ex.: todo dia 5; a cada 90 dias após a última execução).
- Cobrança recorrente do contrato (🔵 módulo Recorrência; antes disso, contas a receber recorrentes do financeiro).
- Painel de contratos: vencendo, SLA estourado, visitas atrasadas.

**Projetos/produção** (marcenaria, móveis planejados, serralheria, vidraçaria, gráfica, comunicação visual)
- Etapas: medição → projeto/arte → aprovação → produção → instalação, com anexos (projeto, arte, prova) e aprovação de arte/prova pelo link.
- Sinal e parcelas por etapa.

## 5. Regras de negócio
- RN-SO-01: OS só passa para "Em execução" com orçamento aprovado (ou tipo de OS configurado "sem aprovação", ex.: garantia ou lava-rápido).
- RN-SO-02: Itens reprovados pelo cliente não são executados nem cobrados; o total da OS considera só os aprovados.
- RN-SO-03: OS de garantia vinculada à original não cobra itens cobertos; peças usadas entram como custo de garantia.
- RN-SO-04: Fechamento de OS exige: itens finalizados, pagamento quitado (ou saldo em conta a receber) e entrega registrada.
- RN-SO-05: Ativo com garantia vigente gera alerta na abertura de nova OS.
- RN-SO-06: Link público de aprovação expira (padrão 7 dias) e é invalidado se o orçamento mudar de versão.
- RN-SO-07: Senha de aparelho armazenada criptografada; leitura auditada; apagada X dias após a entrega.
- RN-SO-08: Numeração sequencial por unidade.

## 6. Endpoints
`/service-orders` (CRUD, filtros por etapa/técnico/tipo/prazo/ativo) · `PATCH /service-orders/{id}/stage` · `/service-orders/{id}/items` · `/service-orders/{id}/checklists` · `/service-orders/{id}/attachments` · `/service-orders/{id}/quotes` (+ `/send`, `/approve`, `/reject`) · `/service-orders/{id}/time-entries` · `/service-orders/{id}/deliver` · `/service-orders/{id}/warranty-claim` · `/service-orders/types` · `/service-orders/checklist-templates` · `/service-orders/contracts` (+ `/generate`) · `/service-orders/visits` (+ `/check-in`, `/check-out`) · Público: `GET /public/service-orders/{token}` (acompanhamento), `GET /public/quotes/{token}`, `POST /public/quotes/{token}/decision`, `POST /public/service-requests` (abertura de chamado).

## 7. Telas
**Backoffice:** Kanban de OS (filtros, cartões com cliente, ativo, prazo colorido, técnico) · Lista · **Nova OS** (assistente: cliente/ativo → relato → checklist e fotos → prazo → comprovante) · Detalhe da OS (abas: resumo, itens/orçamento, checklists, fotos, horas, histórico, financeiro, fiscal) · Tipos de OS e fluxos · Modelos de checklist (editor) · Tabela de mão de obra · Contratos · Agenda de visitas · Relatórios (OS por técnico, tempo médio por etapa, taxa de aprovação de orçamento, retrabalho/garantias).
**App do técnico:** minhas OS/visitas, detalhe, checklist, câmera, peças, horas, assinatura.
**Público:** acompanhamento da OS (linha do tempo), aprovação de orçamento, aprovação de arte/prova, abertura de chamado.

## 8. Critérios de aceite
- CA-SO-01: Busca pela placa `ABC1D23` mostra o veículo, o cliente e as 3 OS anteriores; abrir nova OS preenche cliente e veículo.
- CA-SO-02: Orçamento com 4 itens, cliente aprova 3 pelo link: OS vai para "Aprovada" com total dos 3, item reprovado fica marcado e não é executado.
- CA-SO-03: Aplicar uma peça na OS baixa 1 unidade do estoque do local configurado e registra o movimento vinculado à OS.
- CA-SO-04: Contrato trimestral iniciado em 10/01 gera OS preventivas em 10/04, 10/07 e 10/10 (7 dias antes, com agendamento sugerido).
- CA-SO-05: Técnico sem internet conclui checklist com 6 fotos e assinatura; ao reconectar, tudo é enviado e a OS muda para "Concluída".
- CA-SO-06: OS concluída com R$ 300 em peças e R$ 200 em serviços emite NF-e de R$ 300 e NFS-e de R$ 200 ao pagar.

## Histórico de decisões (sessão de 30/11/2026)
- **Numeração (RN-SO-08)**: sequencial **por empresa**, com incremento atômico numa linha por empresa (sem corrida). Por unidade fica para quando a OS tiver unidade de atendimento.
- **Fluxo (F10-BE-01)**: o fluxo padrão é fixo nesta versão; o tipo de OS configura se exige orçamento aprovado (RN-SO-01), prazo e garantia padrão. Fluxos simplificados por tipo (lava-rápido, dedetização) ficam para depois.
- **Orçamento**: a versão do orçamento é um número na própria OS (os itens são da OS; enviar de novo gera nova versão e novo link; mudar item invalida o link). Opções são itens com o mesmo "grupo de opção".
- **Entrega/pagamento (parte de F10-BE-08)**: a entrega gera a venda do núcleo no canal Ordem de Serviço com os preços do orçamento aprovado; a emissão de NF-e + NFS-e (CA-SO-06) ainda não está ligada.
- **Endpoints**: troca de etapa é `POST /service-orders/{id}/stage`; orçamento é `POST /{id}/quote` (enviar) e `POST /{id}/decision` (aprovação presencial); públicos em `/public/service-orders/quotes/{token}` (+ `/decision`) e `/public/service-orders/tracking/{token}`.
- **Senha do aparelho (RN-SO-07)**: continua no cadastro do ativo do cliente e nunca é entregue ao módulo de OS (campos sensíveis são filtrados no contrato).
- **Orçamento complementar (F10-BE-06)**: em OS com aprovação, item incluído na execução fica "Proposto" e complementar; o envio gera nova versão só com esses itens e a decisão devolve a OS à etapa em que estava (o que já foi aprovado continua valendo).
- **Garantia (RN-SO-03)**: a OS de garantia é aberta a partir da original com garantia vigente, não exige aprovação e os itens cobertos ficam com preço zero (não entram na venda).
- **Armazenagem**: diária configurável após a carência, contada da conclusão; cobrada na entrega como taxa "Armazenagem" da venda.
- **Contratos (CA-SO-04)**: visitas em início + n × periodicidade (meses); a OS é gerada na antecedência configurada com prazo na data da visita; geração disparada pelo painel até existir job por empresa.
- **Chamado público**: `POST /public/service-orders/requests` (empresa pelo domínio), com campo isca e limite de 3 chamados por celular em 24 h.
- **Campo (F10-BE-09)**: visitas são um agregado próprio ligado à OS (agenda por técnico com conflito de horário); check-in/out com coordenadas opcionais (sem permissão de localização o registro vale sem elas). O relatório técnico e o comprovante de entrada saem em PDF pelo gerador próprio, que não desenha imagens: fotos e assinatura aparecem como registro com nome e data.
- **App do técnico (F10-FE-06)**: página "Minhas OS" no próprio painel (mobile-first), com fila offline no IndexedDB e reenvio idempotente; endpoints `/service-orders/me/*` restritos às OS em que o técnico é responsável ou tem visita.
- **Projetos (F10-BE-11)**: nesta versão, a aprovação de arte/prova versionada pelo link `/arte/{token}` (aprovar ou pedir ajustes com comentário). Etapas próprias de projeto e sinal por etapa ficam para depois.
