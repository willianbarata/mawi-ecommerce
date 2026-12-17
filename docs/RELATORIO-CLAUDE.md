# Relatório do desenvolvimento — Claude Code (26/11/2026, tarde e noite)

Tudo commitado na branch `main` (local, sem push). A branch do Antigravity (`feat/antigravity-f1`) já está incorporada.

## Como ver funcionando (para os vídeos)
1. Suba a infraestrutura: `docker compose -f infra/docker-compose.yml -p mawi up -d`
2. Migrações: `dotnet run --project backend/src/Host/Mawi.Api -- migrate`
3. API: `dotnet run --project backend/src/Host/Mawi.Api --no-launch-profile --urls http://localhost:5080`
4. Painel (outro terminal): `cd frontend` e `npx -y pnpm@10.10.0 --filter @mawi/backoffice dev`
5. Empresas de demonstração: `node infra/scripts/demo/seed-demo.mjs`. Os acessos e o roteiro de vídeos estão em **`infra/scripts/demo/README.md`**. Ao terminar esta sessão, a API e o painel ficaram rodando.

## O que foi feito

### F2 — concluída
| Item | Resultado |
|---|---|
| F2-BE-21 Eventos do catálogo | O catálogo não publicava nenhum evento (o checklist dizia que sim). Agora publica criado, alterado (um por gravação) e mudança de preço |
| F2-FE-04 Complementos e kits | Tela Catálogo → Complementos; aba no item para vincular grupos e montar kits |
| F2-BE-12 Etiquetas em PDF | Térmica 40×25, gôndola 60×40 (com "de/por") e folha A4. EAN-13/Code 128. Gerador de PDF próprio, sem dependência (o QuestPDF tem licença comercial) |
| F2-FE-11 Importação de clientes | Pré-visualização antes de gravar, relatório por linha, regra de duplicados |
| F2-QA-01 | CA-CAT-04 agora com as 1.000 linhas da spec |
| F2-QA-02 Performance da busca | Corrigida uma busca que varria a tabela inteira: p95 de 248 ms → 182–208 ms com 100 mil itens. **Ficou no limite da meta (200 ms)**; a causa restante está no [ADR-009](adr/ADR-009-busca-com-rls.md) |
| F2-QA-03 E2E no celular | Passou e revelou um bug real: a variação "P / Azul" voltava do banco como "Azul / P". Corrigido |

### F3 — vendas (em andamento)
| Item | Resultado |
|---|---|
| F3-BE-01 Pedidos | Módulo `sales`: um pedido para todos os canais. Preço do motor de preço congelado; desconto rateado (RN-SAL-04); acima de 10% exige supervisor; pagamentos com troco; numeração sem buracos por unidade (testada com pedidos simultâneos) |
| F3-BE-05 Estoque (parcial) | Recebido reserva, concluído baixa, cancelado libera. Falta o kit baixar os componentes |
| F3-BE-02 Orçamentos | Preços garantidos até a validade; vencido, a conversão recalcula e avisa (CA-SAL-02). PDF A4 com os dados da loja. Envio do texto pelo WhatsApp |
| F3-FE-01/02/03 Telas | Vendas: lista, detalhe (linha do tempo, receber com troco, avançar status, cancelar), novo pedido com totais calculados pelo servidor, orçamentos |
| F3-BE-06 + F3-FE-04 Pix | Módulo `payments` com PSP **simulado**: QR Code e copia e cola no padrão do Banco Central, contador e confirmação automática; o pedido fica pago sozinho. Confirmação repetida não duplica (CA-PAY-02). Trocar pelo PSP real é só um adaptador |
| F3-BE-03 Cupons (parcial) | Percentual com teto, valor, frete grátis, mínimo, limites total/por cliente, 1ª compra, validade, canais. O uso conta ao finalizar, com trava (testado: limite 2 com 3 pedidos simultâneos → 2 passam). Falta vale-troca |
| Painel inicial | Os cartões "Vendas hoje", "Ticket médio" e "Pedidos em aberto" agora mostram números reais |

### Empresas de demonstração
- **Pizzaria Bella Napoli** e **Moda Urbana Store**, com fotos geradas, grade, complementos, estoque, clientes, promoções, tabela de revenda, pedidos em vários estados e orçamentos.
- Dados da loja (CNPJ, endereço) preenchidos, para aparecerem no PDF.

## Números
- Backend: **457 testes** passando (1 de performance roda só com `MAWI_PERF_TESTS=1`).
- Frontend: lint, typecheck e testes 24/24. E2E novos: complementos, etiquetas, importação de clientes, grade + foto no celular.

## Pontos de atenção
- **Busca com 100 mil itens no limite** (ver ADR-009). Para fechar com folga, há três opções no ADR; recomendo decidir junto com a hospedagem (ADR-003).
- **Unidade "Matriz"**: quando a empresa é criada e usada na hora, a unidade nasce com o nome "Matriz" antes de o evento trazer o nome do negócio. O script de demonstração corrige isso; o ajuste definitivo fica no módulo de Organização.
- **E2E em paralelo** falham nesta máquina por carga (Postgres no Docker do Windows): rode com `--workers=1`.
- Decisões de negócio ainda pendentes travam a F3: **PSP** (Asaas/Mercado Pago/Efí) para Pix e cartão de verdade, e **WhatsApp Business** para notificações.

## Próximos passos sugeridos
1. Escolher o PSP (Asaas, Mercado Pago ou Efí) e escrever o adaptador real + webhook verificado (RN-PAY-01) e a reconciliação (RN-PAY-03).
2. F3-BE-03/04: cupons, crédito do cliente e trocas/devoluções.
3. F3-BE-10: financeiro básico (contas a receber a partir dos pedidos fiados).

---

## Revisão do trabalho do Antigravity (F3 + backend da F4) — 27/11/2026, noite

**Resultado:** o trabalho foi grande e, em geral, de boa qualidade. Build sem avisos, 601 testes passando e nenhuma dependência com licença comercial. A branch foi juntada na `main` depois das correções abaixo.

### Problemas encontrados e corrigidos
| Gravidade | Problema | Correção |
|---|---|---|
| **Crítico (segurança/LGPD)** | 20 tabelas (Ecommerce, Storefront, `payment_links`, `channel_configs`) com política de RLS `... OR tenant vazio OR nulo`: qualquer consulta sem empresa no contexto (requisições anônimas, jobs) via dados de **todas** as empresas, inclusive códigos de login de compradores | Migrações `RestoreStrictTenantRls`. Leituras públicas passaram a resolver o tenant por **índices globais mínimos** (`storefront_domains`, `payment_link_slugs` — ADR-008). O teste de RLS agora reprova políticas com `OR`/`IS NULL` |
| Alto | Webhook simulado **anônimo e sem assinatura**: qualquer pessoa podia confirmar pagamentos | Exige login com `sales.orders.write`. O webhook do PSP real virá com HMAC |
| Alto | Coluna `kit_components` criada com padrão `{}` em vez de `[]`: **a lista de pedidos dava erro 500** para todos os pedidos antigos | Migração corrige os dados e o padrão |
| Médio | Domínio da loja sem dono único: duas empresas podiam declarar o mesmo domínio | Domínio único na plataforma (409 `storefront.domain_taken`) |
| Médio | Código de login do comprador gerado com `Random.Shared` (previsível) | `RandomNumberGenerator` e comparação em tempo constante |
| Médio | O cliente da API do frontend não foi regenerado (50 endpoints faltando) | Regenerado |
| **Lacuna** | F4 marcada como pronta **sem catálogo público** (a loja não tinha como listar produtos) | `/public/catalog` (categorias, lista com busca, produto com variações, estoque e promoções) |

### Pendências abertas (não corrigidas ainda)
- **Rotas `/api/v1/public/*` ficam fora do teste de cobertura de isolamento.** Falta um teste entre empresas para carrinho, checkout e conta do comprador.
- Código de login do comprador guardado em texto (expira em 10 min e tem limite de 5 tentativas). O ideal é guardar só o hash.
- Domínio próprio da loja sem verificação por DNS: usar a verificação do módulo Platform (F1).

### Próximo passo do plano
F4-FE-01..06: a loja virtual em si (home com tema e blocos, categoria/busca, página do produto, carrinho, checkout com Pix, obrigado/acompanhamento). O backend está pronto para isso.

## Carrinho e checkout da loja virtual (F4-FE-04/05) — 28/11/2026

Antes de montar as telas, revisei o backend de checkout do Antigravity e corrigi falhas que permitiam **comprar pelo preço que o comprador quisesse**:

| Gravidade | Problema | Correção |
|---|---|---|
| **Crítico** | Cupom de mentira: **qualquer código dava desconto** ("10" ou "PROMO" = 10%, "20" = 20%, o resto R$ 15) | Cupom validado pelas regras reais de Vendas (mínimo, vigência, canal, limites, 1ª compra) e consumido ao criar o pedido |
| **Crítico** | Valor do frete e do desconto vinham do navegador (frete R$ 0 em qualquer CEP) | O comprador escolhe a **regra** de frete; o valor sai da regra cadastrada. Vendas recalcula preço, promoções e cupom do pedido e ignora valores do cliente |
| Alto | Checkout ignorava promoções (ex.: "leve 3 pague 2" sumia no pedido) | Pedido com o mesmo cálculo de preço do painel (linhas com desconto de promoção) |
| Alto | Expiração de 30 min **cancelava pedidos já pagos** (a sessão nunca era concluída) | Pagamento confirmado (evento do PSP) conclui a sessão |
| Médio | Botão "finalizar no WhatsApp" abria conversa com o **próprio comprador** | Abre com o WhatsApp da loja (resolvido pelo domínio, não pelo corpo da requisição) |
| Médio | `GET /checkout/{id}` devolvia nome, telefone, CPF e endereço do comprador | Devolve só status, total e código Pix |
| Médio | Criar a loja ignorava descrição e WhatsApp (só valiam ao editar) | Gravados também na criação |

Novo: `POST /public/ecommerce/checkout/preview` — resumo calculado no servidor (itens com promoção, cupom, opções de frete, total), usado pelas telas.

Telas: carrinho em gaveta, checkout de uma página (dados, entrega com opções de frete, cupom, Pix ou WhatsApp), página do pedido com QR Code Pix que muda sozinha para "Pagamento confirmado". Testado no navegador nas duas lojas de demonstração.

Pendências: produtos com complementos obrigatórios (massa da pizza) ainda entram no carrinho sem escolher o complemento; identificação do comprador por código e "minha conta" ainda sem tela; frete por raio/bairro não testado.

## Cookies (LGPD) e identificação da loja (F4-FE-06) — 28/11/2026, madrugada
- Banner de cookies: "Aceitar todos" / "Só essenciais", escolha guardada no aparelho. GA4 e Meta Pixel só carregam depois de "Aceitar todos" (IDs validados antes de entrar na página).
- Rodapé com razão social, CNPJ, endereço e contato vindos do cadastro da empresa (Decreto 7.962/2013), via `company` em `GET /public/storefront`.
- Próxima tarefa (sessão agendada das 3:40): complementos no carrinho (massa/borda da pizza) — precisa de colunas novas no carrinho e no pedido de Vendas.

## Complementos no carrinho (pizza: massa, borda, adicionais) — 28/11/2026, madrugada (sessão das 3:40)
- A página do produto mostra os grupos de complementos com as regras do catálogo: escolha única (rádio), várias (caixa de seleção) ou com repetição (+/−), "Obrigatório"/"Opcional", "Escolha de 1 a 3", cobrança pelo maior/média. O botão "Adicionar ao carrinho" fica bloqueado até escolher os grupos obrigatórios.
- Novo contrato `ICatalogQueries.PriceModifiersAsync` (Catálogo): valida grupos do próprio item, mín/máx, repetição, disponibilidade e grupos obrigatórios, e calcula o acréscimo com os preços atuais.
- Carrinho (`cart_items.modifiers`, jsonb): guarda as escolhas; a mesma pizza com outra massa vira outra linha. Alterar/remover agora aceita `lineId`.
- Resumo do checkout e pedido em Vendas **recalculam** os complementos no servidor (se o preço do adicional mudar no painel, vale o novo; se a opção ficar indisponível, o checkout recusa com `ecommerce.item_options_invalid`). O pedido congela os complementos na linha (`order_lines.modifiers`) e o preço unitário já inclui o acréscimo. A mensagem do WhatsApp lista as opções.
- Problema encontrado e corrigido: com duas linhas do mesmo produto o cálculo do checkout dava erro 500 (dicionário com chave repetida) — corrigido no Ecommerce e em Vendas.
- Testes: `CA_FOOD_01_02_complementos_no_carrinho_validados_e_precificados_no_servidor`, `CA_FOOD_02_complemento_indisponivel_depois_de_ir_ao_carrinho_bloqueia_o_checkout` e testes de unidade do seletor na loja. Backend completo e frontend (typecheck, lint, test) passando.
- Migrações `AddCartItemModifiers` e `AddOrderLineModifiers` (só adicionam coluna com padrão `[]`) já aplicadas no banco local.
- Pendências: o pedido feito **no painel** (vendas/novo) ainda não tem seletor de complementos; a promoção é calculada sobre o preço base (sem os adicionais). **Não verifiquei no navegador**: a API que está rodando em :5080 é uma cópia antiga publicada por outra sessão e não tive permissão para reiniciá-la nem para subir outra. Para ver as mudanças, reinicie a API a partir do código atual.

## Login do comprador por código e "Minha conta" (F4-FE-05) — 28/11/2026, madrugada
Problemas encontrados e corrigidos antes das telas:

| Gravidade | Problema | Correção |
|---|---|---|
| **Crítico** | A chave que assinava o token do comprador estava **escrita no código-fonte**: quem tivesse o repositório podia forjar um token de qualquer cliente e ver os pedidos dele | Chave derivada de `Jwt:SigningKey` (segredo do servidor) com rótulo próprio; carga em JSON base64url; comparação em tempo constante. Teste prova que o token forjado com a chave antiga é recusado |
| Alto | Token de uma loja valia na loja de **outra empresa** | O token só vale quando a empresa dele é a mesma da loja da requisição (resolvida pelo domínio) |
| Médio | Código de login guardado em texto | Só o hash SHA-256 (com o id como sal). Migração `HashBuyerLoginCodes` renomeia a coluna e invalida os códigos antigos |
| Médio | Pedir códigos sem limite (cada um com 5 tentativas) permitia adivinhar | No máximo 3 códigos por destino a cada 10 minutos (`auth.too_many_codes`) |
| Baixo | "(11) 98888-7777" e "11988887777" eram destinos diferentes | Telefone normalizado para dígitos; e-mail validado |

Telas: ícone "Minha conta" no topo da loja → `/conta` com login sem senha (e-mail ou WhatsApp → código de 6 dígitos) e lista de pedidos com situação. No checkout, "Já comprou aqui? Entrar" preenche nome, e-mail e celular e passa o carrinho para o comprador.

Testes novos: `F4_BE_04_codigo_de_login_so_em_hash_com_limite_de_tentativas_e_de_envios`, `F4_BE_04_token_do_comprador_forjado_ou_de_outra_loja_nao_abre_a_conta`. Backend completo e frontend (typecheck, lint, test) passando.

Pendências: endereços salvos, edição de dados e consentimentos na conta; detalhe do pedido na conta (hoje só a lista). A migração `HashBuyerLoginCodes` **não foi aplicada no banco local** (só nos testes) — rode `dotnet Mawi.Api.dll migrate` ao subir a API nova. Tokens de comprador emitidos antes desta mudança deixam de valer (o comprador entra de novo).

## Isolamento das rotas públicas da loja — 28/11/2026, madrugada
- Nova suíte `PublicStoreIsolationSuite`: duas empresas com loja publicada; o comprador da loja B (pelo domínio da B) usa ids, token de sessão do carrinho, cupom, regra de frete, código de login, token de comprador e id do checkout da loja A. Cobre **todas** as 32 rotas `/api/v1/public/*` (carrinho, checkout, conta, avaliações, favoritos, avise-me, leads, sitemap/feeds, loja e catálogo). Um teste de cobertura falha se aparecer rota pública nova sem cenário (só `/public/platform/*`, de cadastro de empresas, fica de fora).
- Problema encontrado e corrigido: as rotas públicas do e-commerce **confiavam no `storefrontId` enviado pelo navegador**. Na loja B dava para gravar "avise-me", leads e carrinhos com o id da loja A (ficavam na empresa B por causa do RLS, mas com a loja errada). Agora um filtro compara o `storefrontId` da query/corpo com a loja do domínio e responde 404 se for diferente.
- Nenhum vazamento de dados entre empresas foi encontrado (o RLS estrito segurou tudo); o token de comprador entre lojas já tinha sido corrigido na tarefa anterior.
- Backend completo: 375 testes de integração da API passando.

## Telas da loja virtual no painel (F4-FE-09/10) — 28/11/2026, madrugada
Novo item **Loja virtual** no menu do painel (aparece para quem tem `ecommerce.storefront.manage`):
- **Início da loja** (`/loja`): situação (rascunho / no ar / manutenção), publicar, tirar do ar, modo manutenção com mensagem e "Abrir loja". Sem loja ainda, abre direto o cadastro.
- **Dados e domínio**: nome, tipo (loja, catálogo WhatsApp, vitrine), endereço e domínio próprio (validados; domínio em uso por outra empresa mostra o erro do servidor), WhatsApp, SEO e pixels.
- **Aparência**: 5 cores, fonte, cantos, estilo dos cartões, logo e favicon, com **pré-visualização no celular e no computador** e alerta de contraste com botão "Ajustar".
- **Banners** (topo, faixa de aviso, meio, pop-up; período de exibição), **Páginas e blocos** (11 tipos de bloco, ordenar, ocultar, configurações avançadas em JSON validado), **Menus** do topo e do rodapé (só links `/…` ou `https://`), **Políticas** (editar e "Gerar textos padrão" com razão social/CNPJ/e-mail da matriz) e **Frete** (CEP, bairro, raio, frete grátis acima de X, retirada).

Backend ajustado para as telas: os endpoints `/api/v1/storefront/*` e `/api/v1/ecommerce/shipping/rules` devolviam **entidades de domínio** (sem tipo no cliente gerado). Agora devolvem DTOs próprios do painel, com nome e tipo (cliente da API regenerado). Corrigido também: **excluir página, menu, banner ou redirecionamento não limpava o cache** da loja (a página apagada seguia no ar até o cache vencer). Teste: `F4_FE_10_painel_le_a_loja_em_formato_proprio_e_excluir_pagina_tira_do_ar_na_hora`.

Pendências: imagens (logo, banners) são informadas por endereço — falta o envio de arquivo pelo módulo Arquivos; mapa do raio de entrega; editor visual dos blocos (hoje as configurações avançadas são JSON). **Não verifiquei no navegador** (sem permissão para subir servidores nesta sessão): typecheck, lint e testes passam.

## Frete por CEP na página do produto (F4-FE-03) — 28/11/2026, madrugada
- Caixa "Calcular frete e prazo" na página do produto: o comprador digita o CEP e vê as opções da loja (nome, prazo, valor ou "Grátis"). É só estimativa para o item; o frete cobrado continua sendo recalculado no checkout com o carrinho inteiro, pelas regras do servidor.
- Pendente na F4-FE-03: parcelas no cartão (depende do PSP).

## Avaliações, carrinhos abandonados e contatos no painel (F4-FE-12, parcial) — 28/11/2026, madrugada
- Painel → Loja virtual → **Avaliações, carrinhos e contatos**, com abas conforme a permissão: avaliações (aguardando/aprovadas/recusadas, aprovar ou recusar), carrinhos abandonados (contato, valor, itens, lembretes enviados e botão "Chamar no WhatsApp" que abre a conversa — o lojista é quem envia) e contatos da vitrine com a situação (novo, contatado, virou venda, descartado).
- Corrigido: a lista de carrinhos abandonados devolvia o **token da sessão do carrinho** de cada comprador (dava para assumir o carrinho dele); removido. A situação do contato aceitava qualquer texto; agora só as 4 do funil (`ecommerce.lead_status_invalid`).
- Endpoints de avaliações, carrinhos e contatos ganharam nome e tipo no cliente da API.
- Pendências: tela dos feeds (Google/Meta) e relatórios de marketing; quem tem só `ecommerce.leads.read` (sem `ecommerce.storefront.manage`) ainda não vê o item "Loja virtual" no menu.

## Eventos de e-commerce nos pixels (F4-FE-07, parcial) — 28/11/2026, madrugada
- GA4 e Meta Pixel recebem: ver produto, adicionar ao carrinho, iniciar checkout e compra (a compra conta **uma vez por pedido** e só quando o pagamento é confirmado). Só disparam com "Aceitar todos" no banner de cookies e não levam dados pessoais do comprador (só produto, quantidade e valores).
- Testes de unidade cobrem o bloqueio sem consentimento e o formato de cada pixel.
- Pendentes: Google Ads e TikTok (os IDs já são cadastrados no painel, falta carregar os scripts).

---

## Resumo da madrugada de 28/11/2026 (sessão agendada das 3:40) — para ler de manhã

### O que ficou pronto (9 commits locais, nada enviado ao GitHub)
1. **Complementos no carrinho** (pizza: massa obrigatória, borda, adicionais): escolha na página do produto respeitando mín/máx/repetição; botão bloqueado até escolher a massa; carrinho guarda as opções; checkout e pedido em Vendas validam e cobram os complementos **no servidor** com o preço atual do catálogo; pedido mostra as opções.
2. **Cookies LGPD e CNPJ no rodapé**: já estavam prontos da sessão anterior (conferido).
3. **Login do comprador por código e "Minha conta"** (`/conta`): pedidos do comprador; login opcional no checkout preenche os dados. Código guardado só como hash, limite de tentativas e de envios.
4. **Isolamento das rotas públicas**: suíte nova cobrindo as 32 rotas `/public/*` entre duas empresas, com teste que falha se surgir rota pública sem cenário.
5. **Painel → Loja virtual**: dados/domínio/WhatsApp/SEO/pixels, aparência com pré-visualização celular/computador, banners, páginas e blocos, menus, políticas (com geração dos textos padrão), frete, e avaliações/carrinhos abandonados/contatos.
6. Extras da F4: frete por CEP na página do produto; eventos de e-commerce do GA4/Meta só com consentimento.

### Falhas de segurança encontradas e corrigidas
- **Crítico:** a chave do token do comprador estava no código-fonte (dava para forjar acesso aos pedidos de qualquer comprador) e o token valia na loja de outra empresa.
- Rotas públicas aceitavam o `storefrontId` de outra loja vindo do navegador (agora: só a loja do domínio).
- A lista de carrinhos abandonados expunha o token da sessão do carrinho do comprador.
- Excluir página/menu/banner não limpava o cache (seguia no ar).
- Com o mesmo produto duas vezes no carrinho (pizzas com massas diferentes) o checkout dava erro 500.

### Testes
Backend completo passando (376 testes de integração da API + unitários e arquitetura). Frontend: typecheck, lint e testes de loja, painel, i18n e cliente da API passando.

### Como testar nas lojas de demonstração
**Antes:** a API que estava rodando em :5080 é uma cópia antiga publicada por outra sessão (eu não tive permissão para reiniciá-la nem para subir servidores). Pare essa API e suba a do código atual, aplicando as migrações primeiro:
```powershell
cd C:\dev\ecommerce\Ecommerce\backend\src\Host\Mawi.Api; dotnet run -- migrate
```
```powershell
cd C:\dev\ecommerce\Ecommerce\backend\src\Host\Mawi.Api; $env:ASPNETCORE_URLS='http://localhost:5080'; dotnet run
```
(As migrações `AddCartItemModifiers` e `AddOrderLineModifiers` já estão no banco local; falta `HashBuyerLoginCodes`. Logins de comprador antigos deixam de valer.) A loja (:3001) e o painel (:3000) rodam em modo dev e pegam o código novo sozinhos.

- **Pizza com complementos:** http://bellanapoli.localhost:3001 → abra uma pizza → "Adicionar" fica bloqueado até escolher a massa; escolha borda e adicionais e veja o preço mudar; no carrinho aparecem as opções; finalize com Pix e confira o pedido no painel.
- **Minha conta:** ícone de pessoa no topo da loja → e-mail ou celular → o código chega na fila de notificações (sem WhatsApp real ainda, veja em Configurações → Notificações no painel) → lista de pedidos.
- **Frete na página do produto:** http://modaurbana.localhost:3001 → produto → "Calcular frete e prazo".
- **Painel:** http://localhost:3000 (logins no `infra/scripts/demo/README.md`) → menu **Loja virtual** → teste aparência (alternar celular/computador), banners, páginas, menus, políticas, frete e "Avaliações, carrinhos e contatos".

### Pendências
- **Nada foi verificado no navegador** nesta sessão (sem permissão para subir servidores): vale uma passada visual nas telas novas.
- Pedido feito no painel (vendas/novo) ainda sem seletor de complementos; promoção calculada sobre o preço sem os adicionais.
- Imagens de logo/banner por endereço (falta o envio de arquivo); mapa do raio de entrega; editor visual dos blocos.
- Conta do comprador sem endereços salvos, edição de dados e consentimentos.
- Google Ads e TikTok; parcelas no cartão (dependem do PSP); filtros e autocompletar da busca (F4-FE-02); E2E da compra com Pix no celular (F4-QA-04).


## F5 — Cardápio digital, delivery e painel de pedidos — 28/11/2026 (sessão agendada das 8:50)
**Backend (módulo novo `Foodservice`)**: configurações (aceite manual/automático, tempo de preparo, pausa da loja/entrega, pedido mínimo, horário por dia), cardápio por horário (categorias só aparecem e só podem ser pedidas no período), áreas de entrega por bairro, faixa de raio e polígono com taxa/tempo/mínimo calculados no servidor, pedido do cardápio (Pix online ou pagamento na entrega com troco, retirada ou entrega, agendamento, idempotente) que cria o pedido de Vendas no canal **Menu**, painel de pedidos (aceitar, recusar com motivo, pronto, entregador, saiu, entregue — cada passo também avança o pedido de Vendas; pagamento na entrega é lançado ao concluir), acompanhamento público por link secreto, entregadores com app próprio e acerto (dinheiro recebido − taxas), alerta de pedido sem aceite (índice global `pending_acceptances` no padrão da ADR-008 + aviso por WhatsApp/e-mail) e eventos `order.new/updated/unaccepted` no hub.
**Catálogo**: sabores de pizza com preço e nº máximo de sabores **por tamanho** (variação), tipo de grupo `PizzaFlavors` (teto de 4) e contrato `ICatalogMenu` (cardápio inteiro numa chamada, cache de 60 s).
**Loja**: `/cardapio` com abas que acompanham a rolagem, busca, selos, produto com tamanho → pizza desenhada em frações → complementos → observação; sacola no aparelho; checkout com resumo/taxa sempre do servidor; acompanhamento que atualiza sozinho. Link "Cardápio" no topo da loja quando há itens no canal.
**Painel**: Painel de pedidos (kanban com alarme sonoro gerado no navegador, atraso destacado, comanda de 80 mm pelo navegador, entregador, pausar loja/entrega, simular Pix de teste), Cardápio digital (configurações, horários, áreas com desenho das faixas, entregadores e acerto, QR Code com folha para imprimir), Minhas entregas (entregador).

Falhas encontradas e corrigidas:
- **Editor de complementos apagava a configuração de pizza** ao salvar (o rascunho não levava tipo nem limites por tamanho) — corrigido.
- O pedido criado pela loja ignorava o canal informado e era sempre "Ecommerce" (preço/cupom do canal errado para o cardápio) — Vendas agora respeita o canal "menu" e o tipo retirada/entrega.

Testes: `FoodserviceEndpointTests` (CA_FOOD_01, 02, 03, 06 e F5_BE_01/02/06/07/08), 33 cenários novos na suíte de isolamento entre empresas + 5 rotas públicas na suíte da loja, unidade no catálogo (`F5_BE_03_CA_FOOD_01...`), na loja (`menu.test.ts`) e no painel (`board.test.ts`). Backend completo e frontend (typecheck, lint, test) passando.

Decisões (registradas em docs/31 §12): tamanhos = variações; geocodificação **simulada** atrás de `IGeocoder`; acompanhamento e painel por consulta periódica (o hub exige login e o token do painel fica em cookie httpOnly).

Pendências da F5: preço do sabor por tamanho editável na tela; mapa real para desenhar polígonos; cliente SignalR no painel; combos com tela própria; identificação do cliente recorrente com endereço salvo; F5-QA-02 (E2E) e F5-QA-03 (carga); itens de produto/operação (PR/OP) dependem do dono.
**Não verifiquei no navegador**: o início do servidor de pré-visualização foi recusado nesta execução automática. Conferi pela API nova (:5090) com o domínio da pizzaria: cardápio, tamanhos em ordem, taxas por bairro e por distância e o seed completo.


## F6 — Fiscal (somente homologação, provedor simulado) — 28/11/2026 (sessão das 8:50)
**Backend (módulo novo `Fiscal`)**: configuração por unidade (regime, UF/IE/IM, certificado só validade/titular, CSC sem guardar o token, séries, emissão automática por canal, simulação de SEFAZ fora), produção bloqueada pelo checklist e pelo provedor; regras tributárias versionadas por vigência com CBS/IBS/IS e presets (Simples, Presumido, 2026); emissão assíncrona de NFC-e/NF-e/NFS-e pelo Outbox, numeração com `SELECT ... FOR UPDATE` (xmin explícito), chave de 44 dígitos com DV, venda mista (NFS-e para serviços), rejeição traduzida com ação sugerida e reenvio, cancelamento por prazo (CA-FIS-02), CC-e, inutilização só de números livres, contingência de NFC-e, DANFE em HTML, XML, ZIP mensal + resumo ao contador e alerta de certificado. Vendas ganhou `ISalesFiscalQueries` (pedido para a nota).
**Painel**: Fiscal → Notas / Configuração (assistente em 4 passos) / Regras tributárias (com simulador de NCM) / Área do contador, e o cartão "Notas fiscais do pedido" na tela do pedido.

Falha encontrada e corrigida (núcleo):
- **Outbox travava a fila** quando um handler falhava depois de mexer no contexto do banco: o registro da falha tentava salvar de novo a alteração inválida, estourava e a mensagem nunca contava tentativa (ficava sendo reprocessada para sempre na frente das outras). Agora o contexto é limpo antes de registrar a tentativa. Teste: `Outbox_registra_a_falha_mesmo_quando_o_handler_deixa_alteracoes_invalidas`.

Testes: `FiscalDomainTests` (tabela de casos Simples/Presumido/CBS/IBS, vigência, chave de acesso, CA-FIS-02, RN-FIS-07) e `FiscalEndpointTests` (CA-FIS-01 em < 5 s com DANFE, contingência, rejeição 778 + reenvio, venda mista com NF-e/NFS-e, CC-e, cancelamento, inutilização, ZIP e contador somente leitura); 26 cenários novos no isolamento. Backend completo (458 testes da API + 23 de infraestrutura) e frontend passando.

Pendências da F6: adaptador do provedor real (ADR + contratação — fora do escopo desta fase), testes noturnos contra homologação real, XML no armazenamento de arquivos, envio mensal agendado com ZIP anexo, checagem diária do certificado no Worker, simulador de NCM dentro da tela do item, integração da contingência com o PDV offline (F7). **Não verifiquei no navegador** (pré-visualização recusada nesta execução); conferi pela API nova (:5090) com o seed.

## F7 — PDV (em andamento) e falha de autorização corrigida — 28/11/2026 (sessão das 8:50)
- **Crítico corrigido:** a API só aceitava a permissão exata ou `*`; os papéis padrão usam curingas (`sales.*`, `pos.*`, `foodservice.tables.*`), então **Gerente, Caixa, Garçom, Cozinha e Entregador eram barrados** em todas as rotas com permissão específica. `PermissionMatch` agora aplica a mesma regra de curinga do Identity. Junto, o papel **Caixa** deixou de ter `pos.*` (incluiria a autorização de supervisor): migração `NarrowCashierRole`. Teste `Papel_com_curinga_libera_so_as_permissoes_do_prefixo`.
- Backend do PDV (módulo `Pos`, ainda **não commitado como concluído**): terminais com código de pareamento e chave do aparelho, sessão de caixa (abertura, sangria/suprimento com supervisor acima do limite, fechamento cego com quebra de caixa no financeiro), venda idempotente com pagamentos múltiplos e total do servidor, lote offline, etiqueta de balança, desconto com PIN do supervisor, NFC-e pela F6 e fila de impressão para o agente (`/api/v1/agent/*`).
- Testes: CA-POS-01, 02, 04, 05, 06 e agente passando. **CA-POS-03 falha**: no lote de 20 vendas, uma dá conflito de concorrência ao lançar o recebimento no financeiro (conta "Caixa Geral"); o lote não cai (a venda fica para reenviar), mas a causa precisa ser investigada no `FinanceService`.
- Pendências F7: corrigir CA-POS-03; cenários de isolamento das rotas `/pos` e `/agent` (o teste de cobertura vai acusar); cliente da API; app `pos` (telas) e agente de impressão .NET; seed e roteiro de vídeo.

## Resumo do dia — sessão 08:50
**Pronto:** F5 completa no backend e telas (cardápio `/cardapio` na loja da pizzaria, painel de pedidos, cardápio digital no painel, app do entregador, QR Code) e F6 fiscal em homologação com provedor simulado (painel → Fiscal). Correções: Outbox travando a fila, editor de complementos apagando a pizza, curingas de permissão.
**Como mostrar:** roteiros em `infra/scripts/demo/README.md` (seções F5 e F6). Suba a API do código atual e rode `dotnet Mawi.Api.dll migrate` e o seed (`node infra/scripts/demo/seed-demo.mjs`).
**Testes:** backend completo passando até a F6 (458 de integração); na F7 1 teste falhando (CA-POS-03, acima).
**Falta:** terminar a F7 (acima), F8 restaurante e F9 agendamento; nada foi visto no navegador nesta execução (pré-visualização recusada).

## F7 concluída (parcial no agente) e F8 restaurante — 29/11/2026 (sessão da manhã)
**Falhas encontradas e corrigidas**
- **Financeiro lançava o recebimento duas vezes**: a venda lançava o pagamento direto e o evento "pedido pago" (e "Pix confirmado") lançava de novo o total — saldo do caixa inflado. Agora os eventos só completam o que falta do pedido. Junto, o conflito de concorrência na conta (linha disputada) que derrubava venda do lote offline (CA-POS-03) ganhou nova tentativa. Teste reforçado: 20 vendas offline com a fila de eventos rodando ao mesmo tempo e saldo exato.
- **Service worker do PDV prendia o caixa na primeira versão** (página servida do cache para sempre): agora rede primeiro.
- Agentes listavam vazio (200) para caixa de outra empresa → 404; índice da chave do agente documentado como tabela global (ADR-008).

**F7 — PDV**: app `frontend/apps/pos` (login do operador e pareamento por código com a chave do aparelho em cookie HttpOnly, abertura com valor sugerido, venda por teclado/toque com leitor, câmera, `3*`, etiqueta de balança e grade, total do servidor, desconto com PIN do supervisor, vendas em espera, pagamento múltiplo com teclado numérico e troco, fila offline com catálogo no IndexedDB, sangria/suprimento, fechamento cego por cédula). Painel → **Caixas (PDV)** (caixas, código de pareamento, chave do agente, configurações, aberturas e fechamentos). **Agente de impressão** `backend/agents/Mawi.PrintAgent` (serviço Windows/systemd, ESC/POS 58/80 mm com acentos, QR, corte e gaveta; rede 9100, porta/compartilhamento ou console). Verificado no navegador: pareamento, venda com troco R$ 22,10, NFC-e de homologação, desconto de 25% pedindo o PIN do supervisor.

**F8 — Restaurante**: módulo Foodservice ganhou salão (áreas, mesas com QR, comandas por mesa ou cartão), lançamento com preço do servidor e sem duplicar (CA-FOOD-05), envio para a cozinha por praça (roteamento por item/categoria), comanda impressa na fila do caixa da praça, cancelamento de item enviado com permissão e motivo (RN-FOOD-05), transferência e junção, conta com serviço recusável, couvert, divisão igual e pagamentos parciais (CA-FOOD-04), fechamento gerando o pedido no canal Mesa (financeiro/NFC-e como qualquer venda), QR da mesa público (pedir, chamar garçom, pedir conta, aprovação opcional), KDS e **encomendas** (antecedência, capacidade diária, sinal, produção do dia — CA-FOOD-07). Telas: painel → **Salão** (mapa, conta da mesa, cadastro com QR, praças, taxas), **Cozinha (KDS)**, **Encomendas**; loja → `/mesa/{código}`. Componentes de complementos/pizza agora são compartilhados (`@mawi/ui`) entre loja e garçom. Verificado no navegador: mapa, conta da mesa, lançar pizza com massa obrigatória, envio e KDS em modo escuro.

**Testes**: backend completo verde (538 de integração antes das encomendas + novos `DiningEndpointTests`, `PreorderEndpointTests`, isolamento de todas as rotas novas, inclusive públicas); `Mawi.PrintAgent.Tests` (8); frontend `pos` (10), `ui` (16), `backoffice` (28), `storefront` (15).

**Pendências**: F7 — login só por PIN, QR Pix dinâmico na tela, fiado, pré-venda, trocas, instalador e SignalR do agente; F8 — ficha técnica/CMV (F8-BE-08), rodízio e fila de espera (F8-BE-09), painel de senhas, divisão por itens, hub `kitchen` (KDS por consulta), Pix do sinal na loja e tela de encomenda na loja; F9 agendamento.

## F8 (fim) e F9 — Agendamento — 29/11/2026 (sessão da tarde)
**F8**: ficha técnica e CMV (custo da porção pelos insumos com perda e rendimento, CMV % e margem por prato; ao **concluir** o pedido os insumos saem do estoque uma única vez — CA-INV-02 — e o CMV do período usa as baixas reais). Painel → **Produção** (encomendas, produção do dia, itens de encomenda, ficha técnica e CMV). Seed: fichas das pizzas e pudim por encomenda.

**F9 — módulo novo `Scheduling`**: profissionais com expediente semanal e comissão, serviços agendáveis (duração por profissional, intervalo, sinal, online), bloqueios, motor de horários (função pura, CA-SCH-01), **sobreposição barrada pelo banco** (`EXCLUDE USING gist` por profissional — CA-SCH-02: só um de dois clientes simultâneos reserva), reserva online com sinal que expira em 15 min e libera o horário (CA-SCH-03), faltas repetidas exigem sinal, encaixe só com permissão, conclusão que usa sessão de pacote sem cobrar (CA-SCH-04) ou gera venda no canal Agendamento com a comissão do profissional (CA-SCH-06), confirmação pelo link da reserva (CA-SCH-05). Telas: painel → **Agenda** (dia por profissional, novo agendamento em 3 passos, detalhe com chegou/iniciar/concluir/faltou/cancelar/sinal pago, profissionais, serviços, pacotes, comissões, configurações) e loja → **/agendar** e **/reserva/{código}**. Nova empresa de demonstração: **Barbearia Navalha de Ouro** (http://navalha.localhost:3001/agendar).

**Falhas encontradas e corrigidas**
- Configurações padrão (agenda e salão) eram gravadas na primeira leitura: duas requisições simultâneas disputavam o índice único e uma recebia erro 500 (apareceu no teste de corrida do CA-SCH-02). Agora o padrão fica em memória até alguém salvar.
- O menu do painel mostrava telas de módulos que a empresa não tem (barbearia via Salão/Cozinha/Cardápio): agora depende também dos módulos ativos.

**Verificado no navegador**: agendamento online da barbearia (horários respeitando agenda e intervalo, reserva, "Confirmar presença" → Confirmado), agenda do dia no painel com a reserva online e os clientes do seed, conclusão por pacote (saldo 7 → 6).

**Testes**: backend completo verde (595 de integração + 80 de arquitetura antes das telas da F9), novos `SlotEngineTests`, `SchedulingEndpointTests` (CA-SCH-02..06, encaixe), `RecipeEndpointTests` (CA-INV-02) e isolamento de todas as rotas novas, públicas inclusive. Frontend: backoffice 32, storefront 15, ui 16, pos 10.

**Pendências F9**: recursos (salas/equipamentos), recorrência, lista de espera, atendimento a domicílio (F9-BE-06), formulários/anamnese e evolução com dados sensíveis (F9-BE-10/FE-06), turmas (F9-BE-11), app do profissional (F9-FE-07), lembretes automáticos por WhatsApp (precisa do provedor), Pix automático do sinal, arrastar para remarcar e visões semana/mês.

## F9-BE-06 — Recorrência e lista de espera — 29/11/2026 (sessão da noite)
- **Recorrência**: `POST /scheduling/appointments/recurring` repete o mesmo horário local a cada 1–60 dias (2–52 vezes) usando o mesmo reservador do agendamento avulso; cria os que cabem e devolve em `skipped` os que bateram com outro horário (o `EXCLUDE USING gist` continua sendo a garantia). No painel: chave **Repetir** no novo agendamento.
- **Lista de espera**: tabela `scheduling.waitlist` (RLS + permissões do app, migração `AddWaitlist`). Entrada pelo painel (`/scheduling/waitlist`) ou pela loja (`POST /public/booking/waitlist`, só serviços com agendamento online). Ao cancelar (painel ou link do cliente) ou marcar falta, quem está *Aguardando* naquele dia é avisado por WhatsApp pela fila de notificações (provedor simulado) se agora houver horário, e passa a *Avisado*.
- **Correção de tela**: no novo agendamento, o seletor de profissional ficava com largura zero ao lado da data; agora quebra em coluna no celular.
- Isolamento: 4 cenários novos (recorrência, listar/incluir/remover da lista) e o POST público na suíte da loja. Testes `F9_BE_06_*` (recorrência com conflito na 3ª semana; lista de espera do site → cancelamento → Avisado → remoção).
- Verificado no navegador: loja da barbearia num domingo mostra "Dia lotado?" e inclui na lista; o painel mostra a entrada na aba **Lista de espera**; a chave Repetir mostra frequência e quantidade.
- Suítes: integração 602 + 1 ignorado, arquitetura 80, backoffice 32, storefront 15, i18n 3.
- **Pendente em F9-BE-06**: atendimento a domicílio (endereço, deslocamento entre atendimentos).
- **Atendimento a domicílio (fecha F9-BE-06)**: serviço com `atHome` + `travelMinutes` (0–240); o agendamento exige endereço (`scheduling.address_required`) e reserva duração + buffer + deslocamento (`GapMinutes`) no motor de slots, no reservador e na remarcação. Endereço no agendamento, na agenda, na página "Sua reserva" e no painel (aba Serviços com a chave **A domicílio**). Migração `AddHomeService` (colunas em tabelas que já têm RLS). Teste `F9_BE_06_domicilio_exige_endereco_e_reserva_o_deslocamento`. Seed: "Corte em domicílio" na barbearia. Verificado no navegador (agendamento online com endereço → "Sua reserva" mostra o endereço; reserva de teste cancelada). Também corrigi o formulário de serviços, que espremia os campos numéricos. Suítes: integração 603 + 1 ignorado, arquitetura 80, backoffice 32, storefront 15.
- **Agenda em semana, mês e lista (F9-FE-01)**: alternância Dia/Semana/Mês/Lista com filtro por profissional; semana em colunas por dia na mesma faixa de horas; mês em grade segunda→domingo (clicar no dia abre o dia); lista agrupada por dia. **Arrastar para remarcar** no desktop (dia e semana): o topo do card define o horário, arredondado ao passo da agenda, e a remarcação passa pela mesma validação do servidor (conflito vira mensagem). Funções puras testadas (`weekDays`, `monthGrid`, `shiftMonth`, `layoutDays`, `dropTime`). Verificado no navegador, inclusive o arrastar (eventos de drag disparados na página) e a volta ao horário original.
- **Correção — painel deslogando sozinho**: não era o reinício do servidor. Quando o access token vencia, as várias chamadas simultâneas da página tentavam renovar com o mesmo refresh token (que é de uso único); as que perdiam a corrida recebiam 401 e o BFF apagava os cookies. Agora a renovação é única por refresh token (`createSingleFlight` em `@mawi/utils`, reaproveitada por 30 s) no painel e no PDV. Reproduzido antes (4 renovações + 2 falhas no log da API) e conferido depois: 6 chamadas simultâneas só com o cookie de refresh → todas 200, 1 renovação na API. Limite conhecido: com mais de uma instância do Next a corrida volta entre instâncias (resolver na API com uma janela de tolerância para o refresh token anterior).
- **Salas e equipamentos (F9-BE-01)**: cadastro (`/scheduling/resources`, RLS, aba **Salas e equipamentos**), serviço com lista de recursos aceitos e agendamento que ocupa o primeiro livre. A disponibilidade, a reserva e a remarcação consultam o recurso; o banco garante a exclusividade com um segundo `EXCLUDE USING gist` (`ex_appointments_resource_overlap`, que vale até para encaixe). Agenda do dia com **Por sala** e o recurso no detalhe do agendamento. Teste `F9_BE_01_sala_exclusiva_entre_profissionais_e_segunda_sala_libera_o_horario` + 3 cenários de isolamento. Demo: "Cadeira de pigmentação" na barbearia (conferido ao vivo: Bruno às 10h ocupa a cadeira, o Diego perde o horário e recebe 409; reserva de teste cancelada).
- **Correção encontrada no caminho**: com duas restrições de exclusão na mesma tabela, duas reservas simultâneas no mesmo horário podem terminar em *deadlock* (40P01) em vez de violação de exclusão, e a estratégia de repetição do EF embrulhava o erro → 500 no CA-SCH-02. Agora qualquer um dos dois (em qualquer ponto da cadeia de exceções) vira "horário acabou de ser reservado" (409). Suítes: integração 607 + 1 ignorado, arquitetura 80, backoffice 37.
- **Observação de UI**: o tema define `fullWidth` em todo `TextField`; em linhas com vários campos é preciso dar largura explícita (foi a causa dos campos espremidos nesta sessão).

## F9-BE-11 — Turmas / aulas coletivas — 29/11/2026 (sessão da tarde)
- **Domínio**: `ClassSession` (serviço do catálogo, instrutor, sala opcional, horário, capacidade, contador de vagas) e `ClassBooking` (Inscrito, Na espera, Presente, Cancelado), com RLS (migração `AddClasses`) e índice único parcial de celular por aula (fora canceladas).
- **Capacidade sob concorrência**: a reserva incrementa o contador na própria aula e grava com a concorrência otimista (xmin); quem perde a corrida relê e tenta de novo (até 5×). Teste: 8 reservas simultâneas pela loja numa aula de 3 vagas → 3 inscritos e 5 na espera.
- **Lista de espera da aula**: lotou, entra na espera; cancelou uma vaga, o primeiro da espera sobe e recebe aviso por WhatsApp (fila de notificações). **Check-in** consome 1 crédito de pacote do serviço da aula, se o aluno tiver.
- **Grade**: "Nova aula" cria uma aula ou repete por até 26 semanas, pulando semanas em que o instrutor ou a sala já estão ocupados (agendamento ou outra aula); a aula **ocupa o instrutor** no motor de horários dos atendimentos.
- **Telas**: painel → Agenda → **Turmas** (semana, vagas, espera, lista de chamada com presença/cancelar vaga/cancelar aula, inclusão de aluno); loja → **/aulas** (próximas aulas, vagas, reservar ou entrar na espera).
- Endpoints: 7 no painel + 2 públicos, todos na suíte de isolamento. Testes `F9_BE_11_*` (4). Suítes: integração 620 + 1 ignorado, arquitetura 80, backoffice 37, storefront 15.
- **Demo**: nova empresa **Studio Equilíbrio Pilates** (pilates.localhost:3001/aulas) com grade de 4 semanas, sala de aparelhos, primeira aula lotada com 1 na espera e pacote "Plano 8 aulas". Verificado no navegador: reserva pela loja (vagas 3→2), grade no painel, presença com crédito do pacote, cancelamento promovendo a aluna da espera; os dados de teste foram desfeitos.

## F9-BE-10/FE-06 — Fichas/anamnese e evolução com dados sensíveis — 29/11/2026 (sessão da noite)
- **Criptografia em coluna (novo bloco de base)**: `ISensitiveDataProtector` + `AesGcmSensitiveDataProtector` (AES-256-GCM, nonce aleatório por valor, formato versionado `v1.` para rotação de chave, contexto = empresa como dado associado: cifrado copiado para outra empresa ou adulterado não decifra). Chave em `Security:DataEncryptionKey`; a chave de desenvolvimento do appsettings é recusada em produção. 4 testes próprios.
- **Fichas**: `FormTemplate` (texto, sim/não, escolha, escala 0–10, assinatura digitada) vinculada a serviços; ficha sensível exige texto de consentimento, aceito e registrado (data + cópia do texto) na resposta. `FormResponse` guarda as respostas **só cifradas** (o teste confere direto no banco). Reenvio substitui a resposta anterior.
- **Evolução**: `ServiceRecord` com as anotações cifradas, por agendamento; histórico do cliente pelo celular.
- **Acesso**: permissões novas `scheduling.records.read/write` (Proprietário e Gerente têm; Atendente não). Toda leitura de ficha/evolução gera `scheduling.records.view` na auditoria. O link público só preenche — nunca devolve respostas.
- **Telas**: aba **Fichas** (editor de perguntas), **Ficha e evolução** no detalhe do agendamento, **Ficha pré-atendimento** em Sua reserva; componente compartilhado `FormFiller` em `@mawi/ui`.
- Verificado no navegador: cliente respondeu pela página da reserva (botão só libera com obrigatórias + consentimento), painel mostrou as respostas decifradas e registrou evolução; corrigidos no caminho o editor que transbordava na horizontal e a pontuação dobrada ("?:"). Reserva de teste cancelada.
- Suítes: integração 632 + 1 ignorado, infraestrutura 27, arquitetura 80, backoffice 37, storefront 15, ui 18.
- **Pendente**: fotos antes/depois na evolução (Files), app do profissional (F9-FE-07) com permissão de evolução só nos próprios atendimentos.
- **Observação**: a sessão agendada das 19:25 iniciou mas ficou parada esperando aprovação de um comando do PowerShell (não estava em modo automático); esta sessão continuou o trabalho no lugar dela.

## F9-FE-07 — App do profissional — 29/11/2026 (sessão da noite)
- **Backend**: rotas `/scheduling/me` (perfil, agenda, chegada/início, ficha e evolução, comissões) resolvem o profissional vinculado ao usuário logado (`Professional.UserId`); atendimento de outro profissional responde 404. Permissões `scheduling.own.read` e `scheduling.own.records` (o papel Profissional já tinha `scheduling.own.*`); as rotas da recepção continuam proibidas para ele. 7 cenários de isolamento + teste `F9_FE_07_app_do_profissional_ve_e_mexe_so_nos_proprios_atendimentos`.
- **Painel**: página **Minha agenda** (menu próprio para quem tem `scheduling.own.read`), com comissões do mês, atendimentos do dia, Chegou/Iniciar e **Ficha e evolução** em modo "próprio". Em Profissionais, campo **Usuário do app** para vincular.
- **Correções no caminho**: (1) salvar um profissional apagava o vínculo com o usuário (o formulário mandava `userId: null` sempre); (2) o checklist de ativação aparecia para profissional/caixa — agora só para quem tem `org.settings.write`; (3) plurais com zero em pt-BR ("0 atendimento") ganharam caso próprio.
- **Demo**: usuário `diego.barbeiro@mawi.test` (profissional) vinculado ao Diego. Verificado no navegador: menu só com Início/Clientes/Minha agenda/Configurações, agenda só com os clientes dele, ficha em modo próprio.
- Suítes: integração 640 + 1 ignorado, infraestrutura 27, arquitetura 80, backoffice 37.
- **Pendências observadas (anteriores)**: a página Início tem textos fixos fora do i18n e atalhos que o papel do usuário não abre.

## F9-BE-08 — Regras e fechamento de comissões — 29/11/2026 (sessão da noite)
- **Regra por serviço**: o profissional pode ter percentual diferente por serviço; na conclusão vale a regra do serviço, senão o percentual dele.
- **Fechamento**: fecha as comissões em aberto do profissional no período (até 3 meses), marca cada lançamento com o fechamento (não entra em outro) e publica `CommissionsClosedIntegrationEvent` no outbox na mesma transação; o Financeiro cria **uma** conta a pagar por fechamento (idempotente pela origem), com o profissional como favorecido. Migração `AddCommissionClosings` com RLS.
- **Telas**: Comissões → **Fechar período** (com o valor em aberto) e lista de fechamentos; lançamentos fechados marcados; Profissionais → **Comissão por serviço**.
- Teste `CA_SCH_06_regra_por_servico_e_fechamento_do_periodo_vira_conta_a_pagar` (40% no corte, 50% na barba, fechamento de R$ 35, segundo fechamento recusado, conta a pagar no Financeiro após o outbox) + 2 cenários de isolamento. Suítes: integração 643 + 1 ignorado, arquitetura 80, backoffice 37.
- Verificado no navegador: editor de regra por serviço e aba Comissões (a demo não tem atendimentos concluídos no período; o fluxo de fechamento está coberto pelo teste).

## F9-BE-09/FE-03/QA — Lembretes, bloqueios e testes de qualidade — 29/11/2026 (sessão da noite)
- **Lembretes (CA-SCH-05)**: `POST /scheduling/reminders` manda um WhatsApp por agendamento ativo do dia (fila de notificações, provedor simulado) com o link da reserva (`IStorefrontLinks` novo no contrato da Loja dá o endereço público da empresa); nunca repete (`ReminderSentAt`). Botão **Enviar lembretes de amanhã** na agenda. Disparo automático pelo Worker fica pendente (o Worker tem Quartz, mas ainda não há job por empresa).
- **Folgas e bloqueios (F9-FE-03)**: seção em Profissionais (criar por período com motivo, listar 60 dias, remover).
- **QA-01**: propriedades do motor de slots em 600 agendas aleatórias (sementes fixas) — dentro do expediente, alinhado ao passo, sem encostar no ocupado e completo — e dias de troca do horário de verão histórico.
- **QA-02 (carga) achou falha real**: 100 reservas simultâneas davam **500** por esgotamento de conexões do PostgreSQL (53300): o pool padrão do Npgsql (100) é igual ao limite do servidor. Agora o pool dos módulos é limitado a 40 quando a cadeia de conexão não define o tamanho; o excesso espera no pool. Com isso: só 200/409 e nenhuma sobreposição.
- Suítes: integração 652 + 1 ignorado, infraestrutura 29, arquitetura 80, backoffice 37.

## Resumo do dia — sessão 19:25
**Observação sobre a sessão agendada**: a tarefa das 19:25 iniciou, mas ficou parada esperando aprovação do primeiro comando (não estava em modo automático) e não alterou nada; esta sessão (retomada após a renovação dos créditos) fez o trabalho no lugar dela. Pausar a tarefa foi bloqueado pelo modo automático; ela ainda aparece como "em execução" até alguém responder ou encerrar.

**Pronto hoje à noite (tudo commitado localmente, nada enviado)**
- Base: criptografia de dados sensíveis em coluna (AES-GCM por empresa, chave por ambiente).
- F9 Agendamento: fichas/anamnese com consentimento e respostas cifradas + leitura auditada; evolução do atendimento; ficha pré-atendimento pelo link da reserva; app do profissional ("Minha agenda"); comissão por serviço e fechamento que vira conta a pagar; lembretes por WhatsApp; folgas e bloqueios; testes de propriedade e de carga.
- Correções: pool de conexões (500 sob carga), salvar profissional apagava o vínculo com o usuário, checklist de ativação aparecendo para profissional/caixa, plurais com zero, editor de ficha transbordando.

**Como mostrar (empresas de demonstração, ver infra/scripts/demo/README.md)**
- Barbearia (navalha.localhost:3001 / painel): ficha de pigmentação pela página da reserva → painel "Ficha e evolução"; login do Diego → "Minha agenda"; Comissões → regra por serviço e "Fechar período"; "Enviar lembretes de amanhã"; Profissionais → Folgas e bloqueios.
- Studio Equilíbrio Pilates (pilates.localhost:3001/aulas): turmas.

**Testes**: integração 652 + 1 ignorado, infraestrutura 29, arquitetura 80; painel 37, loja 15, ui 18, utils 11, PDV 10.

**O que falta na F9**: fotos antes/depois na evolução; disparo automático dos lembretes e WhatsApp interativo (provedor oficial); remarcar pelo link da reserva e Pix automático do sinal (F9-FE-04); duração por variação do serviço (F9-BE-02); E2E com Playwright do fluxo 6. Depois: F10 — Ordem de Serviço.
- **Adendo 21:20 — Remarcar pelo link (F9-FE-04)**: `POST /public/booking/appointments/{token}/reschedule` — mesmo profissional, só para horário que o agendamento online ofereceria (antecedência, janela, sala) e dentro do prazo da política; grava pela mesma regra do painel. Botão **Remarcar** em Sua reserva. Teste `F9_FE_04_cliente_remarca_pelo_link_so_para_horario_livre_e_dentro_do_prazo` + cenário público de isolamento. Verificado no navegador (11:00 → 15:00 no mesmo link; reserva de teste cancelada). Falta na FE-04 só o Pix automático do sinal.
- **Adendo 21:30 — E2E do fluxo 6 (F9-QA-02)**: `frontend/e2e/tests/scheduling.spec.ts` cria uma empresa nova pelo BFF (loja em domínio *.localhost, serviço com sinal de 30%, barbeiro com 40%), reserva pela loja e chega a "Aguardando o sinal", e no painel marca **Sinal pago → Chegou → Concluir**, conferindo **R$ 40,00** de comissão. Passou na primeira execução (Chrome, 1,4 min; no WebKit do Windows o teste é pulado porque ele não resolve subdomínios de localhost). Rodar com: `cd frontend/e2e; npx playwright test tests/scheduling.spec.ts --project=desktop` com API, painel e loja no ar. Suíte completa do backend no fim: integração 654 + 1 ignorado, infraestrutura 29, arquitetura 80, unitários dos módulos todos verdes.

## F9-BE-02 — Variação do serviço (porte/tamanho) — 29/11/2026 (sessão da noite, continuação)
- **Decisão (registrada em docs/32, histórico)**: o catálogo passa a aceitar grade de variações em **serviços** (kits continuam sem grade); a aba Variações do item foi liberada para serviços.
- **Agenda**: duração por variação (`variantDurations`), com precedência variação → profissional → serviço; preço e nome vêm da variação no catálogo; a variação passa por horários, reserva (painel, loja e recorrência), remarcação e conclusão (a venda sai com a variação). Variação inexistente é recusada. Migração `AddServiceVariants`.
- **Telas**: Serviços mostra os minutos por variação (editáveis); Novo agendamento e a loja pedem o porte antes dos horários e mostram preço/duração de cada um.
- **Demo**: nova empresa **Pet Shop Patas & Cia** (pets.localhost:3001/agendar) com banho e tosa P/M/G. Verificado no navegador: com porte Grande (90 + 10 min), o último horário oferecido é 16:20 no expediente até 18h.
- Teste `RN_SCH_06_duracao_e_preco_pela_variacao_do_servico_porte_do_pet`; teste de domínio do catálogo atualizado para a decisão. Suítes: integração 655 + 1 ignorado, arquitetura 80, catálogo 27.
- **Fotos antes/depois na evolução (fecha F9-BE-10)**: nova finalidade de arquivo `clinical_photo` com permissão de leitura (`scheduling.records.read`): sem ela, abrir ou apagar a foto responde 404, mesmo para quem tem `files.files.read`. A evolução aceita até 10 fotos dessa finalidade (texto ou fotos obrigatório) e devolve links assinados temporários com miniatura. O papel Profissional ganhou `files.files.write` (vale para papéis criados daqui em diante). Tela: "Fotos antes/depois" em Ficha e evolução. Teste `F9_BE_10_fotos_antes_e_depois_na_evolucao_sao_privadas`.
- **Página Início (dívida antiga corrigida)**: todos os textos da página e dos atalhos por perfil (12 perfis) e do checklist foram para o i18n (`dashboard.*`), gerados a partir dos textos existentes; atalhos e cards agora aparecem só para quem tem a permissão (o profissional não vê mais "Vendas hoje" zerado nem atalhos que não abre); "Agenda hoje" deixou de ser fixo em 0 e conta os agendamentos ativos do dia (a agenda toda para a recepção, a própria para o profissional).

## F10 — Ordem de Serviço (núcleo) — 30/11/2026 (madrugada)
- **Módulo novo `serviceorders`** (Contracts/Domain/Application/Infrastructure, schema próprio com RLS estrita nas 4 tabelas): tipos de OS (exige aprovação, prazo e garantia padrão), numeração sequencial por empresa com incremento atômico, abertura com cliente cadastrado ou cadastro rápido (nome + celular) e ativo do cliente validado no módulo de clientes, relato, prioridade, prazo e técnico.
- **Fluxo** Aberta → Em diagnóstico → Orçamento enviado → Aprovada → Em execução ↔ Aguardando peça → Concluída → Entregue → Fechada, com Reprovada e Cancelada. RN-SO-01: tipo com aprovação não executa sem orçamento aprovado; não conclui com peça aprovada não aplicada.
- **Orçamento versionado (CA-SO-02, RN-SO-06)**: preço e nome vêm do catálogo no servidor (peça = produto, serviço = mão de obra); grupos de opção (original × compatível: o cliente escolhe uma); envio gera nova versão, link de 32 caracteres válido por 7 dias e aviso por WhatsApp (fila; provedor simulado); qualquer mudança de item invalida o link; decisão item a item pelo link ou no balcão com quem aprovou; item reprovado não entra no total nem na cobrança.
- **Peças (CA-SO-03)**: reserva ao aprovar; ao aplicar, baixa do estoque com movimento `service_order` vinculado à OS e libera a reserva; cancelamento devolve as reservas.
- **Entrega**: gera a venda do núcleo no canal Ordem de Serviço com os preços do orçamento aprovado (o canal de preço `serviceorders` aceita o preço combinado vindo do módulo; os demais canais ignoram) e os pagamentos informados — a venda não baixa as peças de novo; começa a garantia. OS reprovada é devolvida sem cobrança. RN-SO-05: abrir OS de ativo com garantia vigente devolve o alerta com a OS de origem.
- **Segurança**: o contrato de ativo do cliente não entrega campos sensíveis (`unlock`, senha, PIN) — a senha do aparelho nunca sai do módulo de clientes. A busca de cliente passou a incluir `imei`.
- **Telas**: Ordens de serviço no menu (quadro por etapa com prazo colorido, lista, tipos de OS), Nova OS (busca por nome/telefone/placa/IMEI, ativo com histórico de OS anteriores, cadastro rápido do ativo), detalhe (resumo/diagnóstico, itens e orçamento, ações da etapa, registrar aprovação, aplicar peça, entregar com pagamento, cancelar, histórico, copiar links). Loja: `/orcamento/{token}` (aprovação item a item com opções) e `/os/{token}` (linha do tempo sem notas internas).
- **Testes**: `CA_SO_01`, `CA_SO_02`, `CA_SO_03`, `RN_SO_02` (grupos e versão), `RN_SO_05` (garantia + cancelamento libera reserva), permissões; 16 cenários autenticados + 3 públicos de isolamento; testes de tela do prazo/total. Suítes: integração 681 + 1 ignorado, arquitetura 84, backoffice 40 (OS e clientes reexecutados após o ajuste final).
- **Demo**: nova empresa **Assistência TecFix** (perfil assistência técnica) com 3 tipos de OS, peças com estoque e 4 OS em etapas diferentes. Verificado no navegador: quadro, detalhe, busca por IMEI na Nova OS e aprovação pelo link (escolhida a tela compatível → OS Aprovada com R$ 560 e a original reprovada).
- **Desvios registrados em docs/34**: numeração por empresa (não por unidade); fluxo de etapas fixo com tipos configurando só aprovação/prazo/garantia.

**O que falta na F10**: checklists (BE-03), horas e orçamento complementar (BE-06), OS de garantia vinculada e armazenagem (BE-07), NF-e + NFS-e na entrega (BE-08, CA-SO-06), campo/visitas (BE-09), contratos (BE-10, CA-SO-04), projetos (BE-11), chamado público (BE-12), checklist e fotos na Nova OS, editores de checklist/mão de obra, app do técnico offline, contratos/agenda de visitas e E2E.

## F10 — Ordem de Serviço (continuação) — 30/11/2026
- **Notas na entrega (F10-BE-08, CA-SO-06)**: "Emitir as notas" na entrega chama o Fiscal (homologação, provedor simulado) para a venda da OS: peças em NF-e (com CPF/CNPJ) ou NFC-e e serviços em NFS-e — a divisão já existia no Fiscal (RN-FIS-03); o contrato `IFiscalService` ganhou a opção de NF-e. Falha fiscal não desfaz a entrega. Teste `CA_SO_06_...` (NF-e R$ 300 + NFS-e R$ 200, autorizadas).
- **Orçamento complementar e horas (F10-BE-06)**: item incluído durante a execução (tipo com aprovação) entra como complementar "Proposto"; o envio gera nova versão e link só com os itens novos (a página mostra o total já aprovado); a decisão devolve a OS à etapa de execução em que estava; não conclui com complementar pendente. Apontamento por técnico (iniciar/parar, um aberto por pessoa; fecha sozinho ao concluir/cancelar) com minutos trabalhados.
- **Garantia e armazenagem (F10-BE-07)**: "Abrir OS de garantia" (só com garantia vigente) cria OS vinculada, sem aprovação, prioridade alta, itens cobertos a preço zero (fora da venda; peça usada vira custo). Configuração de carência e diária de armazenagem: a diária entra na entrega como taxa "Armazenagem" da venda; botão "Avisar quem não retirou" manda WhatsApp; ao concluir, aviso "pronto para retirada" com o valor.
- **Checklists (F10-BE-03)**: modelos de entrada/saída com sim/não/N/A, texto, número, fotos, assinatura (desenhada na tela, componente `SignaturePad` no pacote ui) e marcação de avarias por zona; vale para tipos escolhidos; fotos e assinatura são arquivos privados (`service_order_photo`, leitura só com `serviceorders.orders.read`).
- **Peças (F10-BE-05)**: a reserva agora é por item e só quando há saldo; liberação só do que foi reservado. Quando a peça aguardada entra no estoque (evento de saldo do Estoque), a OS em "Aguardando peça" recebe o aviso na linha do tempo e o selo "Peça chegou" no quadro.
- **Contratos (F10-BE-10, CA-SO-04)**: periodicidade em meses a partir do início (sem desvio de fim de mês), antecedência configurável, fim opcional; "Gerar OS preventivas" cria as OS com prazo na data da visita, uma única vez por visita. Disparo pelo painel até existir o job por empresa no Worker.
- **Chamado público (F10-BE-12)**: página `/chamado` da loja abre a OS (cadastro rápido do cliente), com campo isca anti-robô, limite de 3 chamados por celular em 24 h e opção de desligar nas configurações; devolve o link de acompanhamento.
- **Telas**: abas Contratos, Checklists e Configurações; detalhe da OS com checklists (preencher/editar, miniaturas), horas, orçamento complementar, garantia, notas emitidas (DANFE) e armazenagem na entrega.
- **Testes**: `CA_SO_04` (domínio + geração), `CA_SO_06`, `F10_BE_03/05/06/07/12`, armazenagem no domínio; 15 cenários autenticados e 1 público novos no isolamento. Migração `AddServiceOrderExtras` (marca como reservadas as peças já aprovadas antes).
- **Fica para depois na F10**: campo/visitas com geolocalização e relatório PDF (BE-09), projetos com aprovação de arte (BE-11), app do técnico offline (FE-06), tabela de mão de obra, comprovante de entrada impresso e o E2E do fluxo 9.

## F10 — Campo, app do técnico, projetos e fechamento — 30/11/2026
- **Visitas em campo (F10-BE-09)**: agregado próprio (`serviceorders.visits`, RLS) com técnico, janela, endereço (o local de atendimento da OS por padrão), conflito de agenda por técnico, check-in e check-out com hora e geolocalização (sem permissão de localização o registro vale sem coordenadas), relato do técnico e assinatura desenhada na tela. Check-in de OS liberada inicia a execução.
- **Relatório técnico e comprovante de entrada em PDF**: gerador próprio `SimplePdf` (sem dependências) — dados da empresa, cliente/equipamento, relato, diagnóstico, serviços e peças, visitas com horários e coordenadas, checklists e horas. O gerador não desenha imagens: fotos e assinaturas aparecem como registro ("assinado na tela por… em…"), registrado em docs/34.
- **App do técnico (F10-FE-06, CA-SO-05)**: página "Minhas OS" (papel com `serviceorders.own.*`): visitas do dia com mapa, check-in/out, checklist com fotos e assinatura, peça usada, horas e etapas, relatório em PDF. Tudo passa por uma fila no IndexedDB do aparelho: sem internet as ações ficam guardadas (fotos com id local trocado pelo real no envio) e sobem em ordem ao reconectar, cada uma com sua Idempotency-Key (os endpoints do técnico e a entrega aceitam repetição sem duplicar). Endpoints `/service-orders/me/*` só enxergam OS em que o técnico é responsável ou tem visita. Verificado no navegador em tela de celular: check-in online, check-out em modo offline guardado e enviado ao reconectar.
- **Projetos (F10-BE-11)**: arte/prova versionada enviada pelo WhatsApp com link `/arte/{token}`; o cliente aprova ou pede ajustes (com comentário); nova versão invalida a anterior. Etapas próprias de projeto (medição → produção → instalação) e sinal por etapa ficam para depois (registrado em docs/34).
- **Relatórios (F10-FE-07)**: abertas, concluídas, entregues, canceladas, taxa de aprovação de orçamento, tempo médio até concluir, retorno em garantia, faturamento e produção por técnico (OS concluídas, horas e visitas); aba Visitas com a agenda do dia.
- **Testes**: `F10_BE_09_...`, `CA_SO_05_...` (6 fotos + assinatura, reenvio com as mesmas chaves sem duplicar), `F10_BE_11_...`, `F10_FE_07_...`; 18 cenários autenticados + 2 públicos de isolamento; fila offline com 3 testes de unidade. **E2E do fluxo 9** (`frontend/e2e/tests/serviceorders.spec.ts`): Nova OS pela placa → orçamento → aprovação pelo link da loja → peça aplicada → entrega com NF-e R$ 300 + NFS-e R$ 200 autorizadas — passou na primeira execução (Chrome, 45 s). Suítes: integração 729 + 1 ignorado, infraestrutura 29, arquitetura 84, backoffice 44.
- **Demo**: técnico de campo `tiago.tecnico@mawi.test` na TecFix com visita hoje e OS atribuída.
- **F10 fechada**, com ressalvas registradas: fluxo de etapas fixo (tipos configuram aprovação/prazo/garantia), numeração por empresa, geração de preventivas e avisos de retirada disparados pelo painel até existir job por empresa no Worker, PDF sem imagens, PWA instalável do técnico usa a mesma aplicação do painel.

## F11 — CRM e rotinas automáticas — 30/11/2026
- **Módulo `crm`** (Contracts/Domain/Application/Infrastructure, 15 tabelas com RLS): indicadores e RFM por cliente, funis e negócios (kanban com arrastar; no celular, lista com troca de etapa), contatos (formulário do site com UTM, honeypot e limite) com conversão em cliente + negócio, atividades e lista "Hoje", segmentos com contagem na hora, campanhas (assistente público → mensagem → oferta → agendar → revisar; consentimento, limite de frequência, horário de silêncio, excluídos com motivo, receita atribuída), fidelidade (cashback/pontos com extrato, resgate como crédito na loja, estorno na devolução, vencimento; cartões de selos), NPS automático após o pedido concluído e retornos sugeridos.
- **Ficha 360** na aba "Relacionamento" do cliente: indicadores, RFM, saldo, timeline unificada (pedidos, OS, agendamentos, negócios, atividades) com status traduzidos.
- **Vitrine**: `/contato`, `/fidelidade/{token}` (saldo) e `/nps/{token}`.
- **Rotinas por empresa no Worker** (`TenantRoutinesBackgroundService`): lembretes da agenda (F9-BE-09), OS preventivas de contratos e avisos de armazenagem (F10), indicadores, campanhas, NPS e vencimento (F11).
- **Testes**: `CA_CRM_01..04` (o 02 com 500 clientes importados por CSV, 120 sem consentimento), regras de estorno/vencimento/silêncio, isolamento de todos os endpoints `/crm` e dos públicos, rotinas idempotentes. **E2E do fluxo 10** (`crm.spec.ts`): segmento → campanha → envio com 2 enviadas e 1 excluída por falta de consentimento — passou (11 s).
- **Demo**: cashback de 5% e campanha em rascunho na Moda Urbana, cartão de selos e retornos na Barbearia, contatos/negócio/ligação vencida na TecFix (ver README da demo).
- **Ressalvas** (docs/21): sem captcha, sem estorno de selos, sem automações/indicação (fase 2), atividades vencidas só na lista "Hoje".

## Pendências antigas — 30/11/2026 (tarde)
- **Rotinas fiscais no Worker**: checagem diária do certificado A1 (F6-BE-10), fechamento do mês anterior enviado ao contador uma vez por mês (F6-BE-08; o e-mail aponta para a área do contador, sem anexo) e retransmissão das NFC-e em contingência a cada 15 min. Teste `F6_BE_08_...` (envia uma vez só).
- **Busca universal Ctrl+K e unidade ativa (F1-FE-10)**: ícone de busca no cabeçalho ou Ctrl/Cmd+K; telas e ações sem ir ao servidor, clientes/itens/pedidos/OS a partir de 2 letras; setas + Enter. O seletor de unidade aparece com 2+ unidades; a escolha fica guardada por empresa (trocar de empresa não leva a unidade junto) e recarrega a tela. E2E `palette.spec.ts` passou.
- **Unidade validada no servidor**: o middleware só aceita `X-Establishment-Id` de uma unidade da própria empresa (consulta sob RLS com cache); outra empresa ou id inexistente é ignorado. Teste `EstablishmentHeaderTests`.
- **Vitrine: filtros e autocompletar (F4-FE-02)**: preço, só disponíveis, cor/tamanho com contagem, ordenação; lateral no desktop e gaveta de baixo no celular; autocompletar com foto e preço. Teste `F4_FE_02_...` e cenário público de isolamento das facetas. Verificado no navegador (Moda Urbana: filtro Azul → 1 produto; "tên" sugere o tênis).
- Suíte completa do backend antes destas mudanças do catálogo: integração 794 + 1 ignorado, arquitetura 88, infraestrutura 29, unitários verdes.

## Vídeos de demonstração — 30/11/2026
- Kit de gravação em `frontend/e2e/demos/` (Playwright grava as telas com cursor e legendas; ffmpeg monta celular + painel lado a lado em 1080p). Prontos: **cardápio digital e delivery** (Bella Napoli, 1min37) **agendamento online** (Navalha de Ouro, 1min07) **ordem de serviço** (TecFix, 1min34) **loja virtual** (Moda Urbana, 1min34) **CRM** (TecFix, 1min01) **restaurante** (Bella Napoli, 1min27) **caixa/PDV** (Moda Urbana, 1min06) e **CRM campanhas e fidelidade** (Moda Urbana, 1min02).
- Correções que a gravação revelou: cabeçalho da vitrine em uma linha no celular, "1 item" na sacola, agenda do painel mostrava "cadastre os profissionais" enquanto ainda carregava (agora mostra carregamento ou erro com "Tentar de novo").
- **Fotos da vitrine sem expirar**: as páginas da loja ficam em cache e, depois de um tempo parada, o primeiro visitante recebia links assinados de foto já vencidos (fotos quebradas). Agora a vitrine usa o endereço estável `/api/v1/public/catalog/images/{id}/{tamanho}`, que só serve fotos de produto (finalidade `catalog_image`) da própria loja e redireciona para um link assinado novo. Open Graph e JSON-LD usam a URL absoluta. Testes: redirecionamento, 404 para outra loja/outro tipo de arquivo e cenário de isolamento. O cardápio digital ainda usa links assinados (cache de 10 s).
- **Cardápio digital também com fotos estáveis**: o cardápio público (e o pedido pela mesa) usa o mesmo endereço estável das fotos da loja; o cache do cardápio não quebra mais as imagens.
- **Mesa liberada sem chamado pendurado**: pedir a conta pelo QR liga o chamado de garçom; fechar ou cancelar a conta agora encerra o chamado (antes a mesa livre continuava com o sino para o próximo cliente). Teste `F8_BE_04_...` ampliado.
- Rótulo do item enviado: "Na cozinha" → "Enviado" no painel e "Enviado à cozinha" para o cliente (a conta da mesa não acompanha a entrega feita no KDS; o rótulo antigo ficava errado depois de servido).
- **PDV — teclado sobre o valor sugerido**: no pagamento, o total vinha preenchido e o teclado ignorava dígitos (centavos já completos); para lançar R$ 100 no Pix era preciso apagar seis vezes. Agora a primeira tecla começa um valor novo (teclado da tela e do computador). Teste no `Keypad`.
- **PDV — grade ordenada** (P, M, G, GG e depois a cor) e **forma de pagamento traduzida** no fechamento ("Cash" → "Dinheiro"). Testes em `variants.test.ts`.
- **Banco local**: a migração `AccountantMonthSent` (rotina fiscal de hoje) não tinha sido aplicada ao banco de demonstração e quebrava a emissão de NFC-e nas vendas; aplicada com `Mawi.Api migrate`. Ao atualizar o código, rodar as migrações antes de subir a API.
- **CRM — primeira campanha falhava**: em empresa que nunca salvou as configurações do CRM, o envio de campanha criava a configuração padrão duas vezes na mesma requisição e o banco recusava (chave única). `CrmDefaults` agora guarda o que criou na requisição (configurações, funil e programa de fidelidade). Teste de regressão `Empresa_sem_configuracao_de_crm_envia_a_primeira_campanha_sem_erro`.

