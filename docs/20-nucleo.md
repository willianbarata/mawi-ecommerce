# 20 — Núcleo da Plataforma

Status: Rascunho v0.1 · 2026-11-24

O núcleo está sempre ativo para todo tenant. Os módulos comerciais (CRM, e-commerce, cardápio,
agendamento, PDV, OS) **não duplicam** nada que esteja aqui.

Formato de cada módulo: **Objetivo · Agregados · Regras (RN) · Casos de uso · Endpoints · Telas · Critérios de aceite (CA)**.
Os critérios de aceite viram testes automatizados.

---

## 20.1 Plataforma (`platform`)

**Objetivo:** gerenciar a plataforma como negócio: tenants, planos, módulos, cobrança do SaaS, domínios, perfis e onboarding.

**Agregados**
- `Tenant`: nome fantasia, razão social, documento, status (`Trial`, `Active`, `PastDue`, `Suspended`, `Canceled`), perfil principal, revendedor (opcional), data de criação.
- `Plan`: código, nome, preço mensal/anual, módulos incluídos, limites (usuários, unidades, notas/mês, produtos, armazenamento).
- `Subscription`: tenant, plano, adicionais, ciclo, próxima cobrança, método (Pix Automático/cartão/boleto), histórico de faturas.
- `TenantModule`: módulo, status, origem (plano/adicional/cortesia), datas.
- `TenantDomain`: host, tipo (subdomínio padrão/domínio próprio), status de verificação DNS e SSL, primário.
- `BusinessProfile`: código, nome, segmentos atendidos, preset (módulos, terminologia, campos, categorias, papéis, modelos de mensagem, painel).
- `Reseller` (fase 2): parceiro com marca própria, comissão e lista de tenants.

**Regras**
- RN-PLT-01: Todo tenant nasce em **Trial de 14 dias** (configurável) com o plano escolhido.
- RN-PLT-02: Inadimplência: dia +1 aviso; +5 banner no painel; +10 modo **somente leitura**; +30 suspenso. Dados nunca são apagados antes de 90 dias após cancelamento (com exportação disponível).
- RN-PLT-03: Desligar um módulo **oculta** funcionalidades, mas preserva dados.
- RN-PLT-04: Subdomínio é único e segue `^[a-z0-9-]{3,40}$`, com lista de reservados (`app`, `api`, `admin`, `www`...).
- RN-PLT-05: Domínio próprio só é ativado após verificação DNS (CNAME/TXT) e emissão de SSL.
- RN-PLT-06: Aplicar um perfil é **idempotente** e não sobrescreve dados editados pelo cliente.

**Casos de uso:** cadastrar-se (self-service) · escolher segmento → aplicar perfil · trocar plano · ligar/desligar módulo adicional · gerar fatura mensal · processar webhook de pagamento da assinatura · suspender/reativar · adicionar domínio próprio · personificar usuário para suporte (*impersonation*, com auditoria e consentimento) · exportar todos os dados do tenant (LGPD/portabilidade).

**Onboarding (assistente em 5 passos, < 15 min)**
1. Conta: nome, e-mail, celular (verificação por código), senha.
2. Negócio: nome, CNPJ/CPF (consulta automática de razão social e endereço via BrasilAPI), segmento (busca entre os ~200).
3. Identidade visual: logo (upload ou geração a partir das iniciais), cor principal (sugerida a partir do logo).
4. Primeiros dados: importar planilha **ou** usar itens de exemplo do perfil **ou** cadastrar 3 itens rápidos.
5. Pronto: link da loja/cardápio/agenda + QR Code + checklist de ativação (Pix, nota fiscal, WhatsApp, equipe).

**Endpoints (principais):** `POST /public/signup` · `GET /platform/profiles` · `POST /platform/tenants/{id}/apply-profile` · `GET/PUT /platform/subscription` · `POST /platform/modules/{code}/enable` · `POST /platform/domains` · `POST /platform/domains/{id}/verify` · `POST /platform/export` · `POST /webhooks/billing/{provider}`.
Console (super admin): `GET /console/tenants` · `PATCH /console/tenants/{id}/status` · `POST /console/tenants/{id}/impersonate` · CRUD `/console/plans` · `/console/profiles` · métricas (MRR, churn, ativos).

**Telas:** cadastro/onboarding · Minha assinatura (plano, faturas, método de pagamento) · Módulos (loja de módulos com "ativar") · Domínios · Console: lista de tenants, detalhe, planos, perfis, métricas.

**CA**
- CA-PLT-01: Dado um novo cadastro com segmento "Pizzaria", quando concluído, então o tenant tem os módulos de P04 ativos, categorias "Pizzas, Bebidas, Sobremesas", tamanhos de pizza e papéis Garçom/Cozinha/Caixa criados.
- CA-PLT-02: Dado um tenant com 10 dias de atraso, quando um usuário tenta criar uma venda, então recebe `tenant_read_only` e o painel mostra como regularizar.
- CA-PLT-03: Dado um domínio próprio sem CNAME, a verificação falha com instrução clara do registro DNS esperado.

---

## 20.2 Identidade e acesso (`identity`)

**Agregados:** `User` (nome, e-mail, celular, senha, MFA, status, último acesso, foto) · `Membership` (usuário × tenant × unidades × papéis; um usuário pode estar em vários tenants) · `Role` (sistema ou personalizado, lista de permissões) · `Invitation` · `Session/RefreshToken` · `DeviceToken` (PDV, KDS, agente de impressão, totem).

**Permissões:** formato `<modulo>.<recurso>.<acao>` (ex.: `sales.orders.cancel`, `pos.cash.withdraw`, `catalog.prices.write`, `finance.view`). Catálogo central gerado por código; papéis padrão por perfil.

| Papel padrão | Escopo |
|---|---|
| Proprietário | Tudo, inclusive assinatura e exclusão de dados |
| Gerente | Tudo da operação; sem assinatura |
| Caixa | PDV, vendas, clientes (básico) |
| Vendedor/Atendente | Vendas, orçamentos, clientes, agenda |
| Garçom | Mesas, comandas, pedidos |
| Cozinha | KDS |
| Profissional | Própria agenda, próprios atendimentos e comissões |
| Técnico | OS atribuídas, app de campo |
| Entregador | Entregas atribuídas |
| Financeiro | Financeiro, relatórios |
| Contador (somente leitura) | Fiscal e exportações |

**Regras**
- RN-IAM-01: Login por e-mail **ou celular** + senha; opcional *magic link*/código por WhatsApp.
- RN-IAM-02: 5 tentativas erradas → bloqueio de 15 min; alerta ao proprietário.
- RN-IAM-03: **PIN de operador** (4–6 dígitos) para troca rápida de usuário no PDV e no app do garçom, válido só em dispositivo registrado.
- RN-IAM-04: Ações sensíveis (desconto acima do limite, cancelamento, sangria, reabrir caixa) exigem permissão ou **autorização de supervisor** com PIN no próprio terminal.
- RN-IAM-05: Proprietário não pode ser removido enquanto for o único.

**Endpoints:** `POST /auth/login` · `/auth/refresh` · `/auth/logout` · `/auth/forgot-password` · `/auth/mfa/*` · `GET /me` · `GET /me/context` (tenant, unidades, módulos, permissões, terminologia, tema) · `POST /auth/switch-tenant` · CRUD `/identity/users` · `/identity/roles` · `/identity/invitations` · `/identity/devices` (registro de dispositivo com código de pareamento).

**Telas:** login · esqueci a senha · escolher empresa · usuários (lista/convite/edição) · papéis e permissões (matriz) · dispositivos · minha conta (senha, MFA, sessões ativas).

**CA**
- CA-IAM-01: Um caixa sem `sales.orders.cancel` que tenta cancelar uma venda vê o diálogo "Autorização do supervisor"; com PIN válido de gerente, o cancelamento ocorre e é auditado com os dois usuários.
- CA-IAM-02: Um usuário membro dos tenants A e B, logado em A, nunca recebe dados de B (teste de isolamento).

---

## 20.3 Organização (`org`)

**Agregados:** `Company` (dados fiscais do tenant) · `Establishment` (unidade: nome, CNPJ, IE, IM, regime tributário, endereço, telefone, **horários de funcionamento** com exceções/feriados, fuso, logo e cores opcionais) · `TenantSettings` (por módulo) · `CustomFieldDefinition` (entidade-alvo, chave, rótulo, tipo: texto/número/data/lista/sim-não/arquivo, obrigatório, visível no público, ordem) · `Terminology` (sobrescritas) · `AssetType` (tipos de ativo do cliente e seus campos).

**Regras**
- RN-ORG-01: Pelo menos uma unidade ativa; o plano limita a quantidade.
- RN-ORG-02: Horário de funcionamento controla loja/cardápio aberto e slots de agenda, com override manual "Pausar recebimento".
- RN-ORG-03: Campos personalizados nunca apagam dados ao serem desativados (ficam ocultos).

**Telas:** Minha empresa · Unidades · Horários e feriados · Campos personalizados · Tipos de ativo · Terminologia · Aparência (logo, cores, fontes — usada em todo o white label).

---

## 20.4 Catálogo (`catalog`)

**Objetivo:** cadastro único de tudo que se vende: produtos, serviços, kits/combos e insumos.

**Agregados**
- `CatalogItem`: tipo (`Product`, `Service`, `Kit`, `Ingredient`), nome, descrição curta/longa, SKU, códigos de barras (vários), marca, categorias (árvore), unidade de medida (UN, KG, G, L, ML, M, M2, M3, CX, PCT, PAR, HR), **fracionável**, peso/dimensões (frete), imagens (ordenadas), tags, status (ativo/inativo/rascunho), visibilidade por canal (PDV, loja, cardápio, agenda, OS), **dados fiscais** (NCM, CEST, CFOP padrão, origem, CST/CSOSN, código de serviço LC 116/NBS para serviços, classificação tributária CBS/IBS), campos personalizados.
- `Variant`: atributos (ex.: Tamanho=M, Cor=Azul), SKU, código de barras, preço próprio opcional, imagem, peso.
- `AttributeDefinition`: Tamanho, Cor, Voltagem, Sabor... com valores ordenados.
- `ModifierGroup`: nome ("Escolha a borda"), mín/máx de seleção, obrigatório, permite repetir, regra de preço (soma/maior/média) e `Modifier` (nome, preço adicional, item vinculado para estoque, disponibilidade).
- `Kit/Combo`: itens componentes com quantidade; preço fixo ou soma com desconto; componente escolhível ("1 bebida à escolha").
- `Service` (extensão de item): duração padrão, intervalo antes/depois (*buffer*), profissionais habilitados, recursos exigidos, comissão padrão, requer sinal, retorno sugerido em X dias.
- `PriceList`: nome, canal/unidade/cliente/segmento de cliente, vigência, preço por item/variante, **preço por quantidade** (atacado: a partir de 10 un.).
- `Promotion`: tipo (percentual, valor, leve X pague Y, preço fixo, frete grátis), escopo (itens/categorias/canais), vigência, dias e horários ("happy hour"), limites.
- `Category`, `Brand`, `UnitOfMeasure` (com conversão: 1 CX = 12 UN).
- **Aplicação veicular** (perfil P02): `VehicleApplication` (marca, modelo, ano de/até, motor, observação) e `CrossReference` (código OEM, código do fabricante, equivalentes).

**Regras**
- RN-CAT-01: SKU único por tenant; código de barras único por tenant (aviso, não bloqueio, se repetido entre variante e item).
- RN-CAT-02: Preço efetivo = promoção vigente aplicável → tabela de preço do contexto (cliente > canal > unidade) → preço base do item/variante.
- RN-CAT-03: Item com vendas não é excluído, só inativado.
- RN-CAT-04: Alteração de preço registra histórico (quem, quando, de/para).
- RN-CAT-05: Imagens convertidas para WebP em 3 tamanhos (thumb 200, médio 600, grande 1200).
- RN-CAT-06: Kit baixa estoque dos componentes, não do kit.

**Casos de uso:** CRUD de itens/variantes com geração de grade (matriz de atributos) · duplicar item · edição em massa (preço %, categoria, status) · **importação via planilha** (CSV/XLSX com modelo, pré-visualização e relatório de erros) · exportação · busca rápida (nome, SKU, código de barras, código OEM, aplicação veicular) · impressão de etiquetas (código de barras, preço, gôndola) · consulta de NCM.

**Endpoints:** CRUD `/catalog/items`, `/catalog/items/{id}/variants`, `/catalog/categories`, `/catalog/brands`, `/catalog/modifier-groups`, `/catalog/price-lists`, `/catalog/promotions` · `POST /catalog/items/import` · `GET /catalog/items/export` · `GET /catalog/search?q=&channel=` · `POST /catalog/labels` (PDF) · `GET /catalog/vehicle-search?make=&model=&year=`.

**Telas:** lista de itens (cards no celular, tabela no desktop, filtros por categoria/status/estoque) · formulário do item em abas (Geral, Preços, Variações, Complementos, Estoque, Fiscal, Imagens, Canais, Campos extras) · categorias (árvore com arrastar e soltar) · complementos · tabelas de preço · promoções · importação · etiquetas.

**CA**
- CA-CAT-01: Ao gerar grade Tamanho {P,M,G} × Cor {Azul,Preto}, são criadas 6 variantes com SKU `BASE-P-AZU`... editáveis.
- CA-CAT-02: Com promoção "Leve 3 pague 2" na categoria Cervejas, um pedido com 3 itens de R$ 10 tem desconto de R$ 10.
- CA-CAT-03: Busca "pastilha freio gol 2015" retorna peças com aplicação Gol, ano 2015 no intervalo.
- CA-CAT-04: Importação de 1.000 linhas com 3 inválidas cria 997 itens e devolve relatório das 3 linhas com motivo.

---

## 20.5 Estoque (`inventory`)

**Agregados:** `StockLocation` (depósito/loja/veículo do técnico; por unidade) · `StockItem` (saldo por item/variante/local: físico, reservado, disponível, mínimo, máximo, custo médio, localização física "Rua 3 / Prateleira B") · `StockMovement` (tipo: entrada compra, venda, devolução, ajuste, perda/quebra, transferência, consumo de OS, consumo de ficha técnica, inventário; quantidade, custo, documento de origem, lote/série) · `Lot` (número, fabricação, validade) · `SerialNumber` (IMEI/série com status: em estoque, vendido, em garantia) · `PurchaseEntry` (entrada de mercadoria: fornecedor, itens, custos, **importação do XML da NF-e do fornecedor** com vínculo de itens) · `InventoryCount` (inventário/contagem por local, por categoria, com contagem cega) · `Supplier` (fornecedor: CNPJ, contatos, prazos) · `PurchaseOrder` (pedido de compra, fase 2).

**Regras**
- RN-INV-01: Saldo nunca é editado diretamente: só por movimento (rastreabilidade total).
- RN-INV-02: Custo médio ponderado recalculado a cada entrada.
- RN-INV-03: Pedido online **reserva** estoque ao ser criado e libera em cancelamento/expiração (ex.: Pix não pago em 30 min).
- RN-INV-04: Controle por unidade de configuração: "permitir venda com estoque negativo" (padrão sim no PDV, não no e-commerce).
- RN-INV-05: Ficha técnica (alimentação) baixa insumos proporcionalmente ao vender o prato (opcional por item).
- RN-INV-06: Lotes saem por FEFO (vence primeiro, sai primeiro) quando o lote não é informado.
- RN-INV-07: Alerta de estoque mínimo e de validade próxima (X dias configurável).

**Casos de uso:** entrada manual · entrada por XML de NF-e (vincular produto do fornecedor ao item; memoriza vínculo) · ajuste com motivo · transferência entre locais · inventário (gerar → contar no celular com leitor/câmera → conciliar → aplicar) · consulta de saldo por local · histórico (kardex) · curva ABC · sugestão de compra (abaixo do mínimo).

**Endpoints:** `/inventory/locations` · `/inventory/stock?itemId=&locationId=` · `POST /inventory/movements` · `POST /inventory/transfers` · `/inventory/purchase-entries` (+ `POST /import-xml`) · `/inventory/counts` · `/inventory/suppliers` · `GET /inventory/kardex/{itemId}` · `GET /inventory/alerts`.

**CA**
- CA-INV-01: Entrada por XML com 20 itens, sendo 15 já vinculados ao fornecedor: os 15 são vinculados automaticamente e 5 pedem vínculo ou cadastro rápido.
- CA-INV-02: Venda de 1 pizza grande com ficha técnica (300 g de muçarela) baixa 0,300 kg de muçarela.
- CA-INV-03: Contagem de inventário com divergência gera movimentos de ajuste somente após aprovação.

---

## 20.6 Clientes (`customers`)

**Agregados:** `Customer` (tipo PF/PJ, nome/razão social, apelido, CPF/CNPJ, IE, nascimento, gênero opcional, e-mails, telefones com WhatsApp, endereços com CEP, tags, observações, limite de crédito, tabela de preço, origem, campos personalizados, status) · `CustomerAsset` (tipo de ativo, campos, fotos, documentos — ver [01 §5](01-segmentos-perfis.md)) · `Consent` (LGPD: finalidade — marketing WhatsApp/e-mail/SMS, dados de saúde; data, canal, texto aceito; revogação) · `CustomerAccount` (login do cliente final na loja/agenda: e-mail ou celular + código).

**Regras**
- RN-CUS-01: Cadastro rápido exige **apenas nome + celular** (ou só nome no PDV). CPF opcional, validado se informado.
- RN-CUS-02: Detecção de duplicidade por CPF/CNPJ, celular ou e-mail, com **mesclagem** que preserva o histórico.
- RN-CUS-03: Busca por nome, telefone (qualquer formato), documento, placa do veículo, IMEI, nome do pet.
- RN-CUS-04: Mensagens de marketing só para quem tem consentimento ativo; mensagens transacionais (pedido, agenda) não exigem consentimento de marketing.
- RN-CUS-05: Direitos do titular (LGPD): exportar dados do cliente e anonimizar sob solicitação (mantém documentos fiscais exigidos por lei).

**Endpoints:** CRUD `/customers` · `GET /customers/search?q=` · `POST /customers/merge` · CRUD `/customers/{id}/assets` · `/customers/{id}/consents` · `GET /customers/{id}/timeline` · `POST /customers/{id}/anonymize` · `POST /customers/import`.

**Telas:** lista com busca universal · ficha do cliente (resumo, timeline 360, ativos, compras, agendamentos, OS, financeiro, consentimentos) · cadastro rápido (modal) · importação · mesclagem.

---

## 20.7 Vendas (`sales`)

**Objetivo:** **um único agregado de pedido** para todos os canais, para que relatórios, estoque, fiscal e financeiro funcionem igual em todo lugar.

**Agregados**
- `Order`: número sequencial por unidade, canal (`Pos`, `Ecommerce`, `Menu`, `Table`, `Delivery`, `Whatsapp`, `Phone`, `ServiceOrder`, `Appointment`, `Marketplace`), tipo de atendimento (`Counter`, `DineIn`, `Takeout`, `Delivery`, `Shipping`, `Pickup`), cliente, vendedor, itens (*snapshot* do item: nome, SKU, preço, complementos, fiscal), descontos (item e pedido, com motivo e autorizador), acréscimos (taxa de serviço, entrega, embalagem), cupom, total, pagamentos (vários), status, observações, endereço de entrega, agendamento de entrega/retirada, origem (UTM).
- `Quote` (orçamento): validade, itens, condições; converte em `Order`.
- `Return` (devolução/troca): itens devolvidos, motivo, destino do estoque (volta/perda), forma de reembolso (dinheiro, estorno, **vale-troca/crédito do cliente**).
- `Coupon`: código, tipo, valor, mínimo, limite de uso total/por cliente, primeira compra, vigência, canais.
- `StoreCredit`: saldo de crédito/vale-troca do cliente.

**Máquina de estados do pedido**
```
Draft → Placed → Confirmed → InPreparation → Ready → Dispatched → Delivered → Completed
          │          │             │                       │
          └──────────┴─────────────┴──→ Canceled ←─────────┘      Completed → (Returned parcial/total)
Pagamento é independente: Unpaid → PartiallyPaid → Paid → (Refunded/PartiallyRefunded)
```
Cada canal usa um subconjunto (PDV: Draft → Completed direto).

**Regras**
- RN-SAL-01: Preço, nome e tributação são **congelados** no item no momento do pedido.
- RN-SAL-02: Desconto acima do limite do papel exige autorização (RN-IAM-04).
- RN-SAL-03: Cancelamento após pagamento gera estorno ou crédito; após nota emitida, exige cancelamento fiscal (prazo legal) ou devolução.
- RN-SAL-04: Arredondamento de rateio de desconto entre itens: diferença de centavos vai para o item de maior valor.
- RN-SAL-05: Numeração sem buracos por unidade e por série.

**Endpoints:** `/sales/orders` (CRUD + `POST /{id}/place`, `/confirm`, `/status`, `/cancel`, `/items`, `/discounts`, `/payments`) · `/sales/quotes` (+ `/convert`) · `/sales/returns` · `/sales/coupons` · `POST /sales/coupons/validate` · `/sales/store-credits`.

**Telas:** lista de pedidos (todos os canais, filtros por canal/status/período/pagamento) · detalhe do pedido (linha do tempo de status, itens, pagamentos, nota, entrega, reimprimir) · orçamentos (criar, enviar por WhatsApp/PDF, converter) · trocas e devoluções · cupons.

**CA**
- CA-SAL-01: Pedido de R$ 100 com desconto de 10% e taxa de entrega R$ 8 totaliza R$ 98,00.
- CA-SAL-02: Orçamento convertido mantém os preços do orçamento se estiver dentro da validade; fora dela, recalcula e avisa.
- CA-SAL-03: Troca de uma camisa M por G gera devolução + nova venda vinculadas, sem nova cobrança se o valor for igual.

---

## 20.8 Pagamentos (`payments`)

**Objetivo:** receber dinheiro por qualquer meio com uma abstração única, sem acoplar o domínio a um PSP.

**Portas (interfaces)** `IPaymentGateway`: `CreatePixCharge`, `CreateCardCharge` (token), `CreateBoleto`, `Refund`, `GetStatus`, `ParseWebhook`.
**Adaptadores iniciais:** Asaas **ou** Mercado Pago **ou** Efí (escolher 1 para o MVP via ADR; os outros depois). Pagar.me e Stone como evolução.

**Agregados:** `PaymentAccount` (credenciais do PSP do tenant, criptografadas; ou subconta no modelo marketplace da plataforma) · `Charge` (origem: pedido/agendamento/OS/assinatura; método; valor; status `Pending/Paid/Expired/Failed/Refunded`; dados do Pix — copia e cola, QR, expiração; link de pagamento) · `Refund` · `PaymentMethodConfig` (formas aceitas por canal, parcelamento máximo, juros, desconto no Pix).

**Formas suportadas**
| Forma | Online | Presencial (PDV) |
|---|---|---|
| Pix dinâmico (QR na tela/cobrança) | ✅ | ✅ (QR no PDV com confirmação automática) |
| Cartão de crédito/débito | ✅ tokenizado | Lançamento manual da maquininha (MVP) → integração TEF/POS (fase 2) |
| Boleto | ✅ | — |
| Dinheiro | — | ✅ com troco |
| Crediário/fiado (conta do cliente) | — | ✅ gera conta a receber |
| Vale-troca / crédito / cashback | ✅ | ✅ |
| Link de pagamento (WhatsApp) | ✅ | ✅ |
| Pix Automático (recorrência) | 🔵 assinatura de planos e mensalidades | — |

**Regras**
- RN-PAY-01: Confirmação só por **webhook verificado** (assinatura/secret) ou consulta ao PSP; nunca pelo retorno do navegador.
- RN-PAY-02: Webhooks idempotentes (Inbox por `provider_event_id`).
- RN-PAY-03: Job de reconciliação a cada 10 min para cobranças pendentes há mais de 5 min (cobre webhook perdido).
- RN-PAY-04: Split de pagamento (taxa da plataforma) configurável por plano quando o modelo de subcontas for adotado.

**CA**
- CA-PAY-01: Pix pago dispara `PaymentConfirmed` e o pedido vai para `Paid` em menos de 5 s após o webhook.
- CA-PAY-02: Webhook repetido 3 vezes gera uma única confirmação.

---

## 20.9 Fiscal (`fiscal`)

**Objetivo:** emitir documentos fiscais por provedor de API (anti-corrupção), sem implementar comunicação direta com a SEFAZ no início.

**Portas:** `IFiscalProvider`: `IssueNfe`, `IssueNfce`, `IssueNfse`, `Cancel`, `CorrectionLetter` (CC-e), `Disable` (inutilização), `GetStatus`, `GetXml`, `GetDanfe`, `ParseWebhook`.
**Adaptadores candidatos:** Focus NFe, PlugNotas (TecnoSpeed), Nuvem Fiscal, eNotas. Escolher 1 via ADR (critérios: cobertura de NFS-e nos municípios-alvo, preço por nota, contingência NFC-e, suporte à reforma tributária).

**Agregados:** `FiscalConfig` (por unidade: regime — Simples/Presumido/Real/MEI; certificado A1 no provedor; CSC/token NFC-e; séries; ambiente homologação/produção; inscrição municipal; código de tributação municipal) · `TaxRule` (regras por NCM/item/operação → CFOP, CST/CSOSN, alíquotas ICMS/PIS/COFINS/ISS e **CBS/IBS/IS** da reforma tributária) · `FiscalDocument` (tipo, número, série, chave, status `Draft/Processing/Authorized/Rejected/Canceled/Denied/Contingency`, XML, PDF, motivo de rejeição, vínculo com pedido/OS).

**Regras**
- RN-FIS-01: Emissão **assíncrona** (fila): pedido não trava esperando a SEFAZ; status aparece em tempo real.
- RN-FIS-02: Rejeição mostra mensagem traduzida ("NCM inválido no item X") com ação sugerida.
- RN-FIS-03: Venda mista (peças + serviço) em OS gera **NF-e (produtos) + NFS-e (serviços)**, ou NF-e conjugada onde o município permitir.
- RN-FIS-04: Emissão automática configurável por canal (ex.: NFC-e automática no PDV; NF-e manual no atacado).
- RN-FIS-05: XMLs guardados por **5 anos**; exportação mensal em ZIP para o contador (e envio automático por e-mail).
- RN-FIS-06: **Reforma tributária:** modelo de dados preparado para CBS/IBS/IS (transição 2026–2033) desde o início; campos e regras atualizáveis sem migração estrutural (tabela de regras versionada por vigência).
- RN-FIS-07: Sempre começar em homologação; virar para produção exige checklist (certificado, CSC, série, teste autorizado).

**CA**
- CA-FIS-01: Venda no PDV com NFC-e automática retorna DANFE NFC-e para impressão em menos de 5 s (p95) com provedor saudável; com SEFAZ fora, entra em contingência e imprime com aviso.
- CA-FIS-02: Cancelamento fora do prazo legal é bloqueado com orientação de nota de devolução.

---

## 20.10 Financeiro (`finance`)

**Agregados:** `FinancialAccount` (caixa físico, conta bancária, conta PSP, carteira) · `Receivable` e `Payable` (descrição, pessoa, categoria, centro de custo, vencimento, valor, parcelas, status, recorrência, anexos, juros/multa) · `Transaction` (lançamento efetivo em conta) · `Category` (plano de contas simples, preset por perfil) · `CostCenter` · `Commission` (regra por profissional/vendedor/serviço/produto: % ou valor; base: bruto/líquido; gatilho: venda paga/serviço concluído) · `CommissionStatement` (fechamento por período).

**Regras**
- RN-FIN-01: Venda paga gera recebimento conciliado automaticamente na conta da forma de pagamento (dinheiro → caixa; Pix → conta PSP; cartão → recebível D+30 ou D+1 conforme config, com taxa MDR).
- RN-FIN-02: Crediário/fiado gera contas a receber por parcela, com lembrete automático por WhatsApp.
- RN-FIN-03: Fechamento de caixa do PDV gera lançamentos e diferenças (quebra de caixa) categorizadas.
- RN-FIN-04: Despesas recorrentes (aluguel, internet) geradas automaticamente.

**Relatórios:** fluxo de caixa (realizado × previsto) · DRE simplificado · contas vencidas · inadimplência · comissões · resumo por forma de pagamento · exportação para o contador (CSV/OFX).

**Telas:** visão geral (saldo, a receber/pagar da semana, gráfico) · contas a receber · contas a pagar · extrato por conta · categorias · comissões (regras e fechamentos) · conciliação.

---

## 20.11 Notificações (`notifications`)

**Canais:** WhatsApp (**WhatsApp Business Cloud API oficial** da Meta; número próprio do tenant ou número da plataforma), e-mail (SES/SMTP com domínio do tenant), SMS (fallback), push web (PWA), notificações internas (sino no painel).

**Agregados:** `Template` (canal, evento, idioma, corpo com variáveis `{{cliente.nome}}`, aprovação Meta para WhatsApp) · `Message` (destinatário, canal, status `Queued/Sent/Delivered/Read/Failed`, custo, vínculo) · `ChannelConfig` (credenciais) · `NotificationPreference`.

**Eventos que notificam (padrão, configuráveis):** pedido recebido/confirmado/saiu para entrega/entregue · Pix gerado/pago · agendamento confirmado/lembrete 24 h e 2 h/cancelado · OS recebida/orçamento disponível/pronta para retirada · nota fiscal emitida (XML/PDF) · parcela vencendo/vencida · aniversário · retorno sugerido · estoque baixo (para a equipe) · nova avaliação.

**Regras:** fila com repetição e limite de taxa por número; horário de silêncio para marketing (21h–8h); opt-out com palavra-chave ("SAIR"); custo por mensagem contabilizado para cobrança por uso.

---

## 20.12 Arquivos (`files`) e Auditoria (`audit`)

**Arquivos:** upload direto ao storage com URL pré-assinada; tipos permitidos por contexto; limite por plano; processamento de imagens (WebP, tamanhos); assinatura digital simples (desenho na tela + IP + data + hash do documento) para orçamentos, termos de OS e de consentimento.

**Auditoria:** registro imutável (`append-only`) de `who/what/when/where/before/after` para entidades marcadas `[Audited]` e ações sensíveis; consulta no painel (Configurações → Atividades) com filtros; retenção de 2 anos (configurável).

---

## 20.13 Relatórios e painéis (`reports`)

- **Painel inicial por perfil** (cards de indicadores + atalhos): vendas hoje × ontem, ticket médio, pedidos em aberto, agenda do dia, OS por status, contas do dia, estoque baixo.
- Relatórios padrão: vendas por período/canal/item/categoria/vendedor/forma de pagamento/hora do dia · curva ABC · margem por item · clientes que mais compram · clientes inativos · ocupação da agenda · no-shows · produtividade de técnicos · tempo médio de OS · produtos mais vendidos por canal.
- Exportação CSV/XLSX/PDF; agendamento de envio por e-mail (fase 2).
- Implementação: *views* SQL por módulo publicadas para leitura (`reports.v_sales_daily`...) + *materialized views* atualizadas por job para os pesados.


## Histórico de decisões — Fiscal (2026-11-28, sessão automática F6)
- Autorizado pelo dono do produto: implementado **somente em homologação** com o provedor **simulado** (`SimulatedFiscalProvider`) atrás de `IFiscalProvider`. Nenhum certificado real, CSC real, SEFAZ de produção ou provedor comercial. A escolha do provedor real continua pendente de ADR.
- Produção é bloqueada duas vezes: checklist RN-FIS-07 (certificado válido, CSC, IE, uma nota autorizada em homologação) **e** `SupportsProduction = false` do provedor simulado.
- Token CSC não é armazenado (só os 4 últimos dígitos para conferência); do certificado A1 guardamos só validade e titular.
- Emissão automática (RN-FIS-04) só acontece depois que a empresa abre a configuração fiscal (evita notas de teste em quem não usa o módulo). Padrão: NFC-e no PDV e no cardápio.
- Venda mista (RN-FIS-03): itens do tipo Serviço do catálogo vão para NFS-e; os demais para NF-e/NFC-e; as duas notas ficam ligadas.
- Prazos de cancelamento adotados: NFC-e 30 min, NF-e 24 h, NFS-e 7 dias (varia por município — revisar por cidade quando houver provedor real). CC-e só NF-e, até 30 dias e 20 cartas.
- Reforma tributária (RN-FIS-06): CBS, IBS e IS são colunas das regras com vigência própria; presets com o ano-teste 2026 (CBS 0,9% e IBS 0,1%).
- XML guardado no banco por enquanto (sem expurgo); mover para o módulo Arquivos é pendência.
