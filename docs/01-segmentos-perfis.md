# 01 — Segmentos e Perfis de Negócio

Status: Rascunho v0.1 · 2026-11-24

## 1. Estratégia: 200 segmentos, 12 perfis, 1 código

Não existe "um sistema por segmento". Existe um **Perfil de Negócio** (`BusinessProfile`), que é um
**preset de configuração** aplicado no onboarding:

| O perfil define | Exemplo (Pet shop) |
|---|---|
| Módulos ligados | Catálogo, Estoque, PDV, E-commerce, Agendamento, CRM |
| Terminologia | "Cliente" → "Tutor"; "Ativo" → "Pet" |
| Tipo de ativo do cliente | Pet (espécie, raça, porte, peso, nascimento, vacinas) |
| Campos personalizados | Produto: "Espécie indicada", "Validade" |
| Categorias iniciais | Rações, Petiscos, Higiene, Acessórios, Banho, Tosa |
| Serviços de exemplo | Banho P/M/G, Tosa higiênica, Consulta |
| Papéis de usuário | Dono, Atendente, Tosador, Veterinário, Caixa |
| Painel inicial | Agenda do dia + vendas do dia + estoque baixo |
| Modelos de mensagem | "Seu pet está pronto para buscar! 🐶" |

Um tenant tem **um perfil principal** e pode ligar módulos de outros perfis (ex.: padaria = Alimentação +
PDV de mercado). O perfil é só o ponto de partida. Tudo é editável depois.

### Legenda de cobertura

| Ícone | Significado |
|---|---|
| ✅ | Atendido pelos módulos do roadmap principal (Fases F0–F12) |
| 🟡 | Atende o essencial; recursos específicos do nicho ficam para depois |
| 🔵 | Depende de um módulo futuro ([40](40-modulos-futuros.md)) |
| ⛔ | Fora do escopo inicial (exige sistema regulado ou especializado) |

---

## 2. Os 12 perfis

### P01 — Varejo geral (`retail`)
**Módulos:** Catálogo, Estoque, PDV, E-commerce, CRM, Fiscal (NF-e/NFC-e), Financeiro.
**Recursos-chave:** grade (tamanho/cor), código de barras, etiquetas, troca/devolução, fidelidade, catálogo via WhatsApp.

| Segmento | Cob. | Particularidades (resolvidas por configuração) |
|---|---|---|
| Lojas de roupas, roupas infantis, uniformes | ✅ | Grade tamanho × cor, coleção/estação, provador (condicional) |
| Lojas de calçados | ✅ | Grade numeração × cor |
| Lojas de perfumes, cosméticos | ✅ | Lote e validade, amostras, kits |
| Lojas de suplementos, produtos naturais | ✅ | Lote/validade, venda fracionada (granel por peso) |
| Lojas de eletrônicos, celulares | ✅ | Nº de série/IMEI, garantia por item |
| Lojas de informática | ✅ | Série, garantia, combina com OS (P07) |
| Lojas de móveis, colchões, decoração, iluminação | ✅ | Venda sob encomenda, prazo de entrega, montagem agendada |
| Lojas de brinquedos, artigos esportivos, artigos para festas | ✅ | Faixa etária (campo), sazonalidade |
| Acessórios femininos, joalherias | ✅ | Peça única, nº de série, conserto (OS simples) |
| Óticas | 🟡 | Receita (grau OD/OE) como ficha do cliente; laboratório como OS. Exame = P06 |
| Floriculturas | ✅ | Entrega agendada com data/hora, mensagem do cartão |
| Papelarias | ✅ | Listas escolares (kit), serviços (impressão) |
| Produtos religiosos, artesanato, produtos artesanais | ✅ | — |
| Instrumentos musicais | ✅ | Série; conserto via OS |
| Lojas de bicicletas, lojas de motocicletas | ✅ | Série/chassi; oficina via P07 |
| Ferramentas, tintas, materiais de construção, piscinas (loja) | ✅ | Unidades m/m²/L/kg, venda fracionada, tintométrico (campo), entrega |
| Embalagens | ✅ | Venda por caixa/unidade (conversão de unidade), atacado (P12) |
| Lojas de produtos personalizados | ✅ | Produto com personalização (texto/arte do cliente) + produção via OS |
| Doces, chocolates, empórios, adegas | ✅ | Validade, presentes/cestas (kits) |
| Pet shops | ✅ | Ativo = Pet; banho e tosa via P05 |
| Lojas agropecuárias, casas de rações, produtos agrícolas | ✅ | Venda a granel, receituário agronômico (campo), fiado/crediário |

### P02 — Autopeças e motopeças (`auto_parts`)
**Módulos:** P01 + **aplicação veicular** + equivalência de códigos.

| Segmento | Cob. | Particularidades |
|---|---|---|
| Lojas de autopeças | ✅ | Busca por marca/modelo/ano/motor, código OEM, código do fabricante, similares/equivalentes, localização (rua/prateleira), venda para oficinas (crediário PJ) |
| Peças de motos (dentro de lojas de motocicletas) | ✅ | Igual, com catálogo de motos |

### P03 — Mercado e alimentos de balcão (`grocery`)
**Módulos:** Catálogo, Estoque, PDV rápido, Balança, Delivery/E-commerce, Fiscal (NFC-e), Financeiro.

| Segmento | Cob. | Particularidades |
|---|---|---|
| Supermercados, mercearias | ✅ | Leitura rápida, balança, etiquetas de peso (EAN-13 prefixo 2), promoções "leve 3 pague 2", vários caixas |
| Hortifrutis, açougues, peixarias | ✅ | Venda por kg, perdas/quebras, validade curta |
| Distribuidoras de bebidas, adegas | ✅ | Delivery rápido, casco/vasilhame retornável, gelada × natural (variação) |
| Lojas de congelados | ✅ | Validade, delivery |

### P04 — Alimentação / food service (`food_service`)
**Módulos:** Cardápio digital, Delivery, Restaurante (mesas, comandas, garçom, KDS), PDV, Estoque com ficha técnica, Fiscal (NFC-e), Financeiro.

| Segmento | Cob. | Particularidades |
|---|---|---|
| Restaurantes, churrascarias, restaurantes japoneses | ✅ | Mesas, comandas, taxa de serviço, rodízio (preço por pessoa), praças de produção |
| Hamburguerias, lanchonetes, pastelarias | ✅ | Adicionais (grupos de complementos), combos, delivery |
| Pizzarias | ✅ | Pizza meio a meio/3 sabores, tamanhos, bordas, regra de preço (maior/média) |
| Sorveterias, açaiterias | ✅ | Monte o seu (complementos com mín/máx), venda por peso |
| Cafeterias, casas de chá, padarias, confeitarias | ✅ | Balcão rápido + mesas, venda por peso, encomendas |
| Lojas de bolos, empadas e salgados, casas de massas, rotisserias | ✅ | **Encomenda com data de retirada**, sinal via Pix, produção do dia |
| Marmitarias | ✅ | Cardápio do dia, assinatura semanal/mensal (🔵 recorrência) |
| Espetarias, bares | ✅ | Comanda individual (cartão/pulseira), conta dividida, consumação mínima |
| Food trucks | ✅ | PDV no celular, fila de senhas, localização do dia no cardápio |
| Buffets de festas | 🟡 | Orçamento de evento como OS/proposta, agenda de datas. Gestão completa de eventos 🔵 |

### P05 — Beleza e bem-estar (`beauty_wellness`)
**Módulos:** Agendamento, PDV (produtos e serviços), CRM, Pacotes, Comissões, Financeiro, Fiscal (NFS-e).

| Segmento | Cob. | Particularidades |
|---|---|---|
| Barbearias, salões de beleza, esmalterias | ✅ | Agenda por profissional, comissão, assinatura de corte (🔵 recorrência), fila de espera |
| Clínicas de estética, depilação a laser, spas | ✅ | Pacotes de sessões, anamnese, fotos antes/depois, recursos (sala/máquina) |
| Designers de sobrancelhas, extensionistas de cílios | ✅ | Retorno/manutenção (lembrete automático em X dias) |
| Massoterapeutas, personal trainers | ✅ | Agenda com atendimento a domicílio (endereço) |
| Estúdios de tatuagem | ✅ | Sinal obrigatório, termo de consentimento, sessões múltiplas |
| Banho e tosa | ✅ | Ativo = Pet, leva e traz (rota), pacotes |
| Academias, estúdios de pilates | 🟡 | Aulas em turma (capacidade), check-in. Planos e mensalidades 🔵 recorrência/turmas |

### P06 — Saúde (`health`)
**Módulos:** Agendamento, Ficha de atendimento + anamnese, CRM, Financeiro, Fiscal (NFS-e). Dados sensíveis (LGPD art. 11).

| Segmento | Cob. | Particularidades |
|---|---|---|
| Consultórios de psicologia, nutrição, fonoaudiologia, podologia | ✅ | Sessões recorrentes, ficha de evolução simples, pacotes |
| Clínicas de fisioterapia | ✅ | Sessões em série, salas/aparelhos como recursos |
| Clínicas odontológicas | 🟡 | Agenda, orçamento de tratamento (como OS), odontograma 🔵 |
| Clínicas médicas, oftalmologia | 🟡 | Agenda e ficha simples; prontuário certificado, receituário digital e TISS ⛔ |
| Clínicas veterinárias | 🟡 | Ativo = Pet, vacinas (lembrete), internação 🔵 |
| Laboratórios de análises clínicas, centros de diagnóstico por imagem | ⛔ | Exigem LIS/RIS/PACS e integração com equipamentos. Apenas agendamento de coleta/exame |

### P07 — Oficinas e assistência técnica de balcão (`repair_shop`)
**Módulos:** Ordem de Serviço, Ativo do cliente, Catálogo (peças + serviços), Estoque, PDV, CRM, Fiscal (NF-e + NFS-e), Financeiro.

| Segmento | Cob. | Particularidades (ativo) |
|---|---|---|
| Oficinas mecânicas, autoelétricas, borracharias | ✅ | Veículo (placa, marca/modelo/ano, km, chassi), checklist de entrada com fotos |
| Oficinas de motocicletas, bicicletas | ✅ | Moto/bicicleta |
| Estética automotiva, lava-rápidos | ✅ | Veículo + agendamento + OS simples (status: na fila, lavando, pronto) |
| Assistências técnicas de celulares, computadores, eletrodomésticos | ✅ | Aparelho (marca, modelo, IMEI/série, senha/padrão, acessórios deixados) |
| Lojas de informática (serviços) | ✅ | Equipamento, garantia do serviço |
| Chaveiros, costureiras, tapeçarias | ✅ | Item genérico com fotos e descrição |
| Lavanderias | ✅ | OS com itens (peças de roupa), etiqueta, prazo, entrega |
| Gráficas, comunicação visual | ✅ | OS de produção: arte, aprovação de prova, etapas de produção, instalação |

### P08 — Serviços em campo (`field_service`)
**Módulos:** Ordem de Serviço em campo, Agenda de visitas, App do técnico, Contratos de manutenção, Orçamentos, CRM com funil, Estoque (peças/materiais), Fiscal (NFS-e + NF-e), Financeiro.

| Segmento | Cob. | Particularidades |
|---|---|---|
| Ar-condicionado, refrigeração | ✅ | Equipamento no endereço do cliente, PMOC/preventiva periódica (contrato) |
| Energia solar | ✅ | Funil comercial longo, proposta, projeto/instalação em etapas, monitoramento 🔵 |
| Segurança eletrônica, instalação de câmeras, portões eletrônicos, automação residencial | ✅ | Instalação + manutenção recorrente, equipamentos por local |
| Dedetizadoras | ✅ | Certificado de execução, garantia por período, retorno programado |
| Limpeza de estofados, limpeza residencial/comercial, limpeza de piscinas, jardinagem | ✅ | Visitas recorrentes (contrato), rotas, checklist |
| Vidraçarias, serralherias, marcenarias, móveis planejados | ✅ | Medição → orçamento → produção → instalação (etapas da OS) |
| Manutenção elétrica, serviços hidráulicos, reformas, impermeabilização, pintura | ✅ | Orçamento por m²/serviço, etapas, fotos |
| Manutenção industrial, de máquinas agrícolas, de elevadores | ✅ | Equipamento com histórico, contrato de manutenção, chamados |
| Mudanças | 🟡 | Orçamento + agenda de equipe/veículo; inventário de itens |
| Provedores de internet | 🟡 | Instalação/suporte via OS ✅; cobrança recorrente 🔵; gestão de rede ⛔ |
| Empresas de terceirização de serviços, segurança privada | 🟡 | Contratos e OS; escala de postos/folha ⛔ |
| Construtoras | 🟡 | Orçamento, CRM, compras; gestão de obra (cronograma físico-financeiro) 🔵 |

### P09 — Locação e reservas (`rental_booking`) — 🔵 módulo Reservas/Locação
| Segmento | Cob. | Particularidades |
|---|---|---|
| Quadras esportivas, arenas de beach tennis | 🟡→✅ | Agendamento de recurso (quadra) já atende; mensalistas 🔵 |
| Estúdios de fotografia, coworking, espaços para festas | 🟡→✅ | Recurso por hora/dia, sinal, contrato |
| Pesqueiros | 🟡 | Entrada por pessoa (PDV) + venda por kg + reserva de quiosque |
| Locadoras de veículos, ferramentas, equipamentos | 🔵 | Contrato de locação, retirada/devolução, caução, checklist, disponibilidade por item |
| Aluguel de roupas para festas, aluguel de brinquedos | 🔵 | Reserva por data, prova/ajuste (OS), higienização |
| Hotéis, pousadas | 🔵 | Módulo Hospedagem: mapa de quartos, diárias, check-in/out, OTAs |

### P10 — Educação e turmas (`education`) — 🔵 módulo Turmas/Matrículas + Recorrência
| Segmento | Cob. | Particularidades |
|---|---|---|
| Escolas de idiomas, música, dança, futebol, cursos profissionalizantes | 🔵 | Turmas, matrícula, mensalidade, presença |
| Autoescolas | 🔵 | Aulas práticas agendadas (instrutor + veículo como recursos) — agenda já atende parte |
| Academias, pilates (planos) | 🔵 | Planos, check-in, controle de acesso |
| Escolas particulares, creches | 🔵/⛔ | Mensalidades e comunicação 🔵; vida acadêmica oficial ⛔ |

### P11 — Serviços profissionais e vendas consultivas (`professional_services`)
**Módulos:** CRM com funil, Orçamentos/Propostas, Agendamento (reuniões), Contratos e recorrência (🔵), Financeiro, Fiscal (NFS-e).

| Segmento | Cob. | Particularidades |
|---|---|---|
| Escritórios de contabilidade, advocacia, consultoria, agências de marketing, recrutamento e seleção | 🟡 | Funil, propostas, honorários recorrentes 🔵, controle de processos/prazos ⛔ (advocacia) |
| Corretoras de seguros, correspondentes bancários | 🟡 | Funil, renovações (lembretes), comissões; integração com seguradoras/bancos ⛔ |
| Agências de viagens | 🟡 | Funil, proposta, pacote como produto |
| Imobiliárias | 🟡 | Funil + catálogo de imóveis (produto com campos: m², quartos, bairro) + vitrine online; gestão de aluguéis 🔵 |
| Lojas de veículos, concessionárias, lojas de motocicletas (seminovos) | 🟡 | Estoque de veículos (cada um é peça única com placa/chassi), vitrine, funil, financiamento ⛔ |
| Estúdios de fotografia, produtoras de vídeo, organização de eventos | 🟡 | Proposta → contrato → agenda → entrega (OS de projeto) |
| Transportadoras | 🟡 | Orçamento/frete, OS de coleta/entrega; CT-e/MDF-e ⛔ |

### P12 — Distribuição e atacado (`wholesale`) — 🔵 módulo B2B parcial
| Segmento | Cob. | Particularidades |
|---|---|---|
| Distribuidoras atacadistas | 🟡 | Tabela de preço por cliente, pedido de vendedor externo, limite de crédito, NF-e. Força de vendas e rotas 🔵 |
| Distribuidoras de água e gás | ✅ | Pedido rápido por telefone/WhatsApp (busca pelo telefone), vasilhame/casco, entregador, recompra prevista (lembrete) |
| Distribuidoras de bebidas | ✅ | Ver P03 |

---

## 3. Resumo de cobertura

- **~70% dos segmentos** ficam ✅ com as Fases F0–F12 (núcleo + CRM + e-commerce + cardápio + agendamento + PDV + OS).
- **~25%** ficam 🟡: o cliente já consegue usar no dia a dia, mas pede recursos do nicho.
- **~5%** são ⛔ ou dependem de sistemas regulados. Não vender antes de ter o módulo certo.

**Recomendação comercial:** prospectar primeiro P04 (alimentação), P05 (beleza), P07 (oficinas/assistências),
P01 (varejo) e P02 (autopeças). Juntos, são o maior volume de pequenos negócios e ficam 100% atendidos pelo roadmap principal.

---

## 4. Matriz Perfil × Módulo

Legenda: ● ligado por padrão · ○ opcional · — não se aplica.

| Módulo | P01 | P02 | P03 | P04 | P05 | P06 | P07 | P08 | P09 | P10 | P11 | P12 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Núcleo (catálogo, clientes, vendas, pagamentos, financeiro) | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| Estoque | ● | ● | ● | ● | ○ | ○ | ● | ● | ○ | — | — | ● |
| Fiscal | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● | ● |
| CRM | ● | ● | ○ | ○ | ● | ● | ● | ● | ● | ● | ● | ● |
| E-commerce | ● | ● | ○ | — | ○ | — | ○ | — | ○ | ○ | ○ | ○ |
| Cardápio digital + delivery | — | — | ○ | ● | — | — | — | — | — | — | — | ○ |
| Restaurante (mesas/KDS) | — | — | — | ● | — | — | — | — | — | — | — | — |
| Agendamento | ○ | — | — | ○ | ● | ● | ○ | ● | ● | ● | ● | — |
| PDV | ● | ● | ● | ● | ● | ○ | ● | ○ | ● | ○ | — | ○ |
| Ordem de serviço | ○ | ○ | — | — | — | ○ | ● | ● | ○ | — | ○ | — |

---

## 5. Ativo do Cliente (conceito transversal)

Muitos segmentos atendem **algo do cliente**, não só o cliente. Para não criar "módulo de pet",
"módulo de carro" e "módulo de celular", existe um único agregado `CustomerAsset` com **tipos de ativo**
configuráveis:

| Tipo de ativo (preset) | Campos padrão |
|---|---|
| Veículo | placa, marca, modelo, ano fab/mod, cor, chassi, motor, km atual, combustível |
| Moto / Bicicleta | placa (opcional), marca, modelo, ano, cor, chassi/quadro |
| Aparelho eletrônico | tipo, marca, modelo, IMEI/série, cor, senha/padrão (criptografado), acessórios |
| Pet | nome, espécie, raça, porte, sexo, nascimento, peso, pelagem, alergias, vacinas |
| Imóvel / Local | endereço, tipo, área, observações de acesso |
| Equipamento | tipo, marca, modelo, série, capacidade (BTUs, kWp...), data de instalação, local |
| Pessoa dependente | nome, nascimento, parentesco (ex.: criança na escola, paciente menor) |
| Genérico | nome, descrição, fotos |

Tudo que acontece com o ativo (OS, agendamento, venda, garantia, vacina) aparece na **linha do tempo do ativo**.
