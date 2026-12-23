# 30 — E-commerce (`storefront` + `ecommerce`)

Status: Rascunho v0.1 · 2026-11-24

## 1. Objetivo
Loja virtual white label, rápida e mobile-first, usando **o mesmo catálogo, estoque, clientes, pedidos,
pagamentos e fiscal do núcleo**. O módulo `storefront` (vitrine) é a **base comum** dos sites públicos:
loja, cardápio digital ([31](31-cardapio-restaurante.md)) e agenda online ([32](32-agendamento.md)).

## 2. Modos de loja

| Modo | Para quem | Como funciona |
|---|---|---|
| **Catálogo WhatsApp** | Lojas pequenas que fecham venda na conversa | Vitrine + carrinho → "Enviar pedido pelo WhatsApp" (mensagem formatada). Pedido é criado como `Placed` e pagamento opcional por link |
| **Loja completa** | Quem vende online de verdade | Carrinho, frete, checkout com pagamento, conta do cliente, acompanhamento |
| **Vitrine/portfólio** | Imobiliárias, veículos, móveis planejados | Itens sem botão de compra, com "Tenho interesse" → lead no CRM |

## 3. Vitrine (`storefront`)

**Agregados:** `Storefront` (por tenant/unidade: tipo, domínio, status publicado, SEO padrão, idioma, moeda, pixels/analytics) · `Theme` (preset de layout + tokens: cores, fonte, raio de borda, estilo de cards; gerado a partir da aparência da empresa) · `Page` (Início, Sobre, Contato, Políticas, páginas livres) composta por **blocos** (`Block`: banner/carrossel, vitrine de categoria, grade de produtos, produtos em destaque, texto, imagem, depoimentos, mapa e horários, Instagram, FAQ, CTA WhatsApp) · `Menu` (navegação) · `Banner` · `Redirect` (301 para SEO) · `Policy` (troca, privacidade, entrega — modelos prontos editáveis).

**Regras**
- RN-STF-01: Editor visual simples por blocos (sem *page builder* livre) para manter qualidade e performance.
- RN-STF-02: Páginas públicas renderizadas no servidor (SSR/ISR) com cache por tenant e **revalidação por evento** (preço mudou → revalida o produto).
- RN-STF-03: Meta de performance: LCP < 2,5 s em 4G, CLS < 0,1, Lighthouse mobile ≥ 90.
- RN-STF-04: SEO: URLs amigáveis (`/p/camiseta-basica-azul`, `/c/camisetas`), título/descrição editáveis, Open Graph, **JSON-LD** (Product, Offer, BreadcrumbList, LocalBusiness), `sitemap.xml` e `robots.txt` por domínio, canonical.
- RN-STF-05: Loja fechada/em manutenção mostra página própria; fora do horário permite pedido agendado (configurável).
- RN-STF-06: Conformidade: banner de cookies (LGPD) com recusa fácil, página de política de privacidade, CNPJ e endereço no rodapé (exigência do Decreto 7.962/2013 para comércio eletrônico).

## 4. E-commerce (`ecommerce`)

### 4.1 Funcionalidades

**Navegação e produto**
- Home por blocos, categorias com filtros (preço, marca, atributos de variação, disponibilidade), ordenação, busca com autocompletar e tolerância a erros, "você quis dizer".
- Página de produto: galeria com zoom, seletor de variações (indisponíveis riscadas), preço "de/por", parcelamento ("3x de R$ 33,30 sem juros"), preço no Pix com desconto, estoque baixo ("últimas 3 unidades"), cálculo de frete por CEP, descrição, especificações (campos personalizados públicos), avaliações, produtos relacionados, compartilhar no WhatsApp.
- Autopeças: busca "Meu veículo" (marca/modelo/ano) que filtra o catálogo inteiro.

**Carrinho e checkout**
- Carrinho persistente (anônimo por cookie → vinculado ao logar), cupom, frete, resumo.
- **Checkout de uma página** e *mobile-first*: identificação (e-mail/celular + código, sem senha obrigatória) → entrega (CEP preenche endereço; retirada na loja) → pagamento (Pix, cartão, boleto) → revisão.
- Checkout como visitante permitido.
- Pix: QR + copia e cola + contador de expiração + confirmação automática na tela (SignalR/polling).
- Página de obrigado com status em tempo real e link de acompanhamento.

**Frete e entrega**
- Integrações: **Melhor Envio** e/ou **Frenet** (cotação Correios + transportadoras), etiquetas e rastreio.
- Frete próprio: por faixa de CEP, por bairro, por raio (km) com valor fixo/por km, frete grátis acima de X, retirada na loja (com horário), entrega agendada (data/janela — floricultura, móveis).
- Prazo de produção/manuseio por item (sob encomenda) somado ao prazo do frete.

**Pós-venda e conta do cliente**
- Minha conta: pedidos, rastreio, endereços, dados, consentimentos, crédito/cashback, favoritos, recompra em 1 clique.
- Notificações de status por WhatsApp/e-mail.
- Solicitação de troca/devolução pela conta (gera `Return` para aprovação).
- Avaliações de produto (somente compradores, com moderação).
- Recuperação de carrinho abandonado (1 h e 24 h, WhatsApp/e-mail com consentimento, cupom opcional).
- Avise-me quando chegar (produto sem estoque).

**Marketing**
- Cupons, frete grátis, promoções do núcleo.
- Pixels: Meta, Google Analytics 4, Google Ads, TikTok (configuração sem código) com eventos de e-commerce padrão.
- Feed de produtos para Google Merchant Center e Catálogo do Meta (Instagram Shopping/WhatsApp catálogo). A loja é a do domínio; cada variação é uma oferta, com o mesmo preço e estoque da vitrine. Produto sem foto ou sem preço fica de fora. Idade e gênero (exigidos pelo Google para roupas e calçados) vão no link (`ageGroup`, `gender`), escolhidos no painel.
- Pop-up de captura (cupom de primeira compra) com consentimento.

**Marketplaces** (🔵 fase futura): Mercado Livre, Shopee, Amazon via integrador (ex.: hub) ou API direta — catálogo e estoque sincronizados, pedidos entrando no `sales`.

### 4.2 Agregados próprios
- `Cart` (itens com variante e quantidade, cupom, CEP, frete escolhido, cliente/visitante, expiração).
- `CheckoutSession` (etapas, cotações de frete, `Charge` vinculada, idempotência).
- `ShippingMethod` / `ShippingRule` / `ShippingQuote` / `Shipment` (etiqueta, rastreio, eventos).
- `ProductReview` · `Wishlist` · `BackInStockSubscription` · `AbandonedCart`.

### 4.3 Regras
- RN-ECO-01: O preço do carrinho é **recalculado** no checkout (preço/estoque/cupom podem ter mudado); diferenças são exibidas antes de pagar.
- RN-ECO-02: Pedido criado ao gerar o pagamento; estoque reservado por 30 min (Pix) ou até a confirmação (cartão); boleto reserva por 3 dias úteis (configurável).
- RN-ECO-03: Pedido pago → `OrderPaid` → baixa de estoque, NF-e (se automática), notificação e preparo.
- RN-ECO-04: Nenhum dado de cartão passa pelo nosso backend (tokenização do PSP no navegador).
- RN-ECO-05: Proteção antifraude básica: limite de tentativas de cartão por cliente/IP; análise antifraude do PSP.
- RN-ECO-06: Direito de arrependimento (7 dias, CDC art. 49) suportado no fluxo de devolução.

### 4.4 Endpoints públicos (resolvidos pelo host)
`GET /public/store` (config, tema, menus) · `GET /public/pages/{slug}` · `GET /public/catalog/categories` · `GET /public/catalog/items?category=&q=&filters=&cursor=` · `GET /public/catalog/items/{slug}` · `POST /public/shipping/quote` · `/public/cart` (GET/POST/PATCH/DELETE itens) · `POST /public/checkout` · `GET /public/orders/{token}` · `POST /public/auth/code` + `/verify` · `/public/account/*` · `POST /public/reviews` · `POST /public/back-in-stock`.

### 4.5 Telas
**Públicas (storefront):** home · categoria/busca · produto · carrinho (drawer) · checkout · obrigado/acompanhamento · minha conta · páginas institucionais.
**Backoffice:** Loja online → Aparência (tema e blocos com pré-visualização celular/desktop) · Páginas · Menus · Banners · Frete · Pagamentos online · Domínio · SEO · Marketing (pixels, feeds) · Avaliações · Carrinhos abandonados · Pedidos online (filtro do `sales`).

## 5. Critérios de aceite
- CA-ECO-01: Visitante no celular compra uma camiseta M azul com Pix em até 6 toques após o carrinho; o pedido aparece no backoffice como "Pago" após o webhook e o estoque da variante cai 1.
- CA-ECO-02: Produto que esgotou durante o checkout é sinalizado antes do pagamento e não pode ser comprado.
- CA-ECO-03: CEP 01001-000 com regra "frete grátis acima de R$ 199" e carrinho de R$ 210 mostra opção grátis além das cotações.
- CA-ECO-04: Página de produto contém JSON-LD `Product` válido (validador do Google) com preço e disponibilidade.
- CA-ECO-05: Lojas de dois tenants nunca mostram itens uma da outra, mesmo com slugs iguais.
- CA-ECO-06: Modo "Catálogo WhatsApp": ao finalizar, abre o WhatsApp do lojista com mensagem contendo itens, quantidades, total, nome e endereço do cliente.

## Histórico de decisões (sessão de 30/11/2026)
- **Filtros (F4-FE-02)**: preço (final, com promoção), disponibilidade, atributos de variação (mesma chave = OU, chaves diferentes = E) e ordenação (relevância, preço, nome, desconto). Com filtro ou ordenação, a API avalia até 200 itens da busca/categoria em memória — suficiente para os pilotos; acima disso precisa de índice/visão materializada (F12-BE-07).
- **Marca** ainda não é filtro: o item não expõe a marca na vitrine. **Tolerância a erros e "você quis dizer"** ficam para depois; o autocompletar usa a mesma busca do catálogo.
- **Fotos na vitrine**: endereço estável por foto (`/api/v1/public/catalog/images/{id}/{thumb|medium|large}`) com redirecionamento para o link assinado do momento; só arquivos de foto de produto da própria loja. Evita fotos quebradas em páginas servidas do cache.
