# 40 — Módulos Futuros

Status: Rascunho v0.1 · 2026-11-24

Módulos que ampliam a cobertura dos segmentos 🔵 de [01](01-segmentos-perfis.md). Ficam **depois** do roadmap
principal, mas a arquitetura já está preparada para eles (núcleo + eventos + recursos de agenda). Cada um
precisa de uma spec própria completa antes de começar.

| Ordem sugerida | Módulo | Atende | Resumo |
|---|---|---|---|
| F1 | **Recorrência e assinaturas** (`subscriptions`) | Academias, pilates, escolas, clube de barbearia, marmitas semanais, contratos de manutenção, provedores de internet, honorários de escritórios | Planos do tenant para os clientes dele; cobrança recorrente via **Pix Automático**/cartão/boleto; régua de cobrança; congelamento; upgrade/downgrade; inadimplência com bloqueio de benefício |
| F2 | **Turmas e matrículas** (`education`) | Escolas de idiomas, música, dança, futebol, cursos, autoescolas, academias | Cursos, turmas, matrícula, grade, presença, reposição, mensalidade (via F1), contrato de matrícula, comunicação com responsáveis, check-in por QR |
| F3 | **Locação e reservas** (`rental`) | Locadoras de veículos, ferramentas, equipamentos, roupas de festa, brinquedos, espaços para festas, coworking | Itens locáveis (unidade individual com série), calendário de disponibilidade, contrato, caução, retirada/devolução com checklist e fotos, multa por atraso, manutenção entre locações (OS) |
| F4 | **B2B e força de vendas** (`b2b`) | Distribuidoras, atacadistas, indústrias pequenas, autopeças para oficinas | Portal B2B com login do cliente PJ, tabela por cliente, pedido mínimo, limite de crédito, app do vendedor externo (offline), rotas de visita, comissões por vendedor |
| F5 | **Integrações de delivery e marketplaces** (`integrations`) | Alimentação, varejo | iFood/99Food/aiqfome (pedidos no painel, cardápio e status sincronizados), Mercado Livre/Shopee/Amazon (catálogo, estoque, pedidos), entregadores sob demanda |
| F6 | **Assistente de IA** (`ai`) | Todos | Descrição de produto e SEO a partir da foto; atendente de WhatsApp que consulta o cardápio, faz pedido e agenda horário; resumo do dia para o dono ("vendas caíram 12% na terça, item X parou de vender"); sugestão de preço e de compra; transcrição do relato da OS por áudio. Com limite de uso por plano e registro do custo |
| F7 | **Hospedagem** (`hospitality`) | Hotéis, pousadas | Mapa de quartos, tarifas por temporada, reservas, check-in/out, FNRH digital, consumo no quarto (comanda), channel manager (Booking, Airbnb) via integrador |
| F8 | **Saúde avançada** | Odontologia, veterinária, clínicas | Odontograma, plano de tratamento, carteira de vacinação pet com lembretes, internação veterinária, receituário simples. Prontuário certificado SBIS/CFM e TISS só com parceiro especializado |
| F9 | **Gestão de obras e projetos** (`projects`) | Construtoras, reformas, energia solar, móveis planejados | Cronograma físico-financeiro, etapas com medições, compras por obra, diário de obra com fotos |
| F10 | **Imóveis e veículos** (`listings`) | Imobiliárias, lojas de veículos, concessionárias | Catálogo especializado (imóvel: tipo, m², quartos, finalidade; veículo: FIPE, km, opcionais), portais (OLX, Webmotors, ZAP), gestão de locação imobiliária (repasse, contratos) |
| F11 | **TEF/POS integrado** | Todos com PDV | Integração com maquininhas (Stone, Cielo, Rede, PagBank, Mercado Pago Point) e TEF; split automático; conciliação de recebíveis de cartão |
| F12 | **Portal do revendedor** | Seu canal de vendas | Parceiros com marca própria, cadastro de clientes, comissões, materiais, níveis |
| F13 | **App nativo** (opcional) | Todos | Só se a PWA não atender (ex.: notificações iOS avançadas, Bluetooth de impressoras). Avaliar React Native/Expo reaproveitando `api-client` |

## Critério para promover um módulo futuro ao roadmap
1. Pelo menos **10 clientes pagantes** ou leads qualificados pedindo.
2. Spec completa aprovada (mesmo formato dos módulos 30–34).
3. Não exige alterar invariantes do núcleo (se exigir: ADR primeiro).
