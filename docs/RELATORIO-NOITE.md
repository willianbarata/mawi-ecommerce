# Relatório do desenvolvimento autônomo

Atualizado a cada iteração. **Commits apenas locais** (nenhum remote configurado, nada enviado).

## Status (06:00): F0 ✅ · F1 ✅ quase toda · F2 em andamento (Catálogo ✅ · Clientes ✅ · Estoque ✅ com telas — próximo: arquivos/imagens, tabelas de preço e promoções)

### Retomada das 4h25 — o que foi feito
- **Auditoria** (F1-BE-13): trilha imutável — a aplicação só insere e lê (UPDATE/DELETE revogados no banco, provado por teste). Registra logins, inclusão/alteração/suspensão de membros, papéis, autorização de supervisor, módulos e aparência. Consulta em `GET /api/v1/audit/entries`.
- **Catálogo** (F2): produto, serviço, kit e insumo; SKU e código de barras únicos; **grade de variações** (Tamanho × Cor gera as combinações com SKU derivado — CA-CAT-01); complementos com mín/máx e preço **pelo maior/média/soma** (pizza meio a meio — CA-FOOD-01/02); dados fiscais (NCM, CEST, CFOP, origem, CST, serviço LC 116, campo CBS/IBS); aplicação veicular e códigos OEM para autopeças (CA-CAT-03); histórico de preço; **busca sem acento por palavras** (índice trigram); **importação CSV** com relatório de erros por linha (CA-CAT-04).
- **Telas**: lista do catálogo com busca e filtros, formulário em abas (Geral, Preços com margem, Variações, Fiscal, Canais, Códigos), importação de planilha (com modelo para baixar) e categorias.
- **Clientes** (F2): PF/PJ, cadastro rápido só com nome, aviso de celular/e-mail repetido ("cadastrar mesmo assim"), documento duplicado bloqueado, endereços com CEP, **itens do cliente** pelo tipo de ativo (placa, IMEI, pet...), busca universal (nome, telefone formatado, documento, placa), consentimentos LGPD com histórico, mesclar duplicados, exportar e anonimizar. Telas em `/clientes`. E2E novo (4 casos) passando.
- **Estoque** (F2, backend): locais (loja, depósito, carro do técnico; permitir ou não negativo), saldo só muda por movimento, **custo médio ponderado**, mínimo/máximo e localização física ("Rua 3 / Prateleira B"), **lotes com validade saindo por FEFO**, **número de série/IMEI** por unidade, transferência entre locais levando lote e custo, **kardex** imutável (UPDATE/DELETE revogados no banco), alertas de mínimo (com sugestão de compra) e de validade. Fornecedores, entrada manual com rateio de frete e **importação do XML da NF-e**: cria o fornecedor pelo CNPJ, lê lotes/validade, impede importar a mesma nota duas vezes e **memoriza o vínculo** código do fornecedor → item (CA-INV-01). **Inventário com contagem cega**: quem conta não vê o saldo; ajustes só na aprovação (CA-INV-03). API para vendas/PDV/OS (baixa, estorno, reserva). 12 testes de domínio + 8 de API + 27 cenários de isolamento.
- **Telas do Estoque** (menu Estoque): saldos por local com alertas, lançar entrada/saldo inicial/ajuste/perda (com lote, validade e IMEI), transferir, novo local, ficha do item com mínimo/máximo/localização, lotes e kardex; **Entradas**: importar o XML da nota, vincular cada item ao catálogo (com fator de conversão, ex.: pacote com 50) e lançar; **Inventário**: abrir, contar pelo celular (somando a cada leitura) e aprovar. E2E com 3 fluxos (6 casos) passando.
- **Leitor de código de barras pela câmera** (componente reutilizável no pacote de UI): abre a câmera traseira, lê EAN/Code 128/QR e vibra; já está no seletor de item (lançamentos, vínculo da nota e inventário) — um único resultado é selecionado sozinho. Funciona no Chrome/Android; no iPhone (Safari) ainda não há leitura pela câmera: aparece a opção de digitar ou usar leitor USB/Bluetooth.
- **Preços e promoções** (F2, backend): tabelas de preço por cliente, etiqueta do cliente (ex.: "revenda"), canal ou unidade, com vigência e **preço de atacado por quantidade**; promoções percentual, desconto em reais, **leve X pague Y** (as unidades mais baratas saem de graça — CA-CAT-02), preço fixo e frete grátis, por item/categoria/canal, com dias da semana e **happy hour** (inclusive passando da meia-noite) e limite por pedido. O motor de preço (`POST /api/v1/catalog/pricing/quote`) decide: tabela mais específica → melhor promoção por linha (sem acumular). 8 testes de domínio + 3 de API + 9 cenários de isolamento. **Telas**: Catálogo → Tabelas de preço (para quem vale, vigência, preço por item e por quantidade) e Promoções (tipo, categorias/itens, canais, dias, horário, limite) com **simulador** de carrinho que mostra o preço que o cliente pagaria agora. E2E (4 casos) passando.
- **Arquivos** (F2, backend): envio direto ao storage por URL pré-assinada (ou upload direto até 10 MB), tipos permitidos por finalidade (imagem do catálogo, logo, anexo, documento), **tipo conferido pelo conteúdo** (um .exe renomeado para .png é recusado), imagens convertidas para **WebP em 200/600/1200 px** sem ampliar e corrigindo a rotação da câmera, uso de espaço e cota por tenant. Biblioteca nova: **SkiaSharp (MIT)**. 3 testes de API + 8 de domínio + 6 cenários de isolamento.
- **Fotos dos itens**: aba **Imagens** no item (galeria ou câmera do celular, até 10, primeira é a capa); o item guarda o id do arquivo e a API devolve as URLs das 3 versões; miniatura aparece na lista do catálogo. Arquivo de outro tenant é recusado.
- **Bug real encontrado pelo E2E e corrigido**: na importação, o 2º item ficava sem dados fiscais (instância compartilhada no EF). Teste de regressão adicionado.

### F1 — o que ficou pronto
- **Identity**: login por e-mail ou celular, bloqueio após 5 tentativas, refresh rotativo com detecção de roubo (revoga a família), troca de empresa, `/me/context`, equipe (adicionar, papéis, suspender, proteção do último proprietário), 11 papéis padrão, papéis personalizados com curingas, **PIN de operador e autorização de supervisor** (CA-IAM-01).
- **Platform**: cadastro público (cria conta + proprietário, desfaz se falhar), 12 perfis + 181 segmentos com busca sem acento, 3 planos, liga/desliga módulos com limite do plano, domínio próprio com verificação DNS (TXT), **régua de inadimplência** (somente leitura aos 10 dias — CA-PLT-02), console protegido por escopo próprio (o "*" do dono não dá acesso).
- **Organization**: unidades (CNPJ, regime, endereço, telefone), horário de funcionamento com feriados/horário especial/virada da meia-noite/fuso/pausa, aparência white label, terminologia por tenant, campos personalizados, tipos de ativo (veículo, aparelho, pet...), consulta CNPJ/CEP (BrasilAPI + ViaCEP).
- **Frontend**: login real, assistente de cadastro (conta → negócio → cor → pronto), menu pelo contexto, troca de empresa, telas de Unidades, Aparência (pré-visualização + correção de contraste), Equipe, Módulos e Minha conta (senha e PIN). Tema e terminologia aplicados já no servidor.
- **Pendentes da F1**: MFA TOTP, auditoria, personificação para suporte, telas de campos personalizados/console (APIs prontas), cobrança da assinatura via PSP (depende da escolha do PSP).

### Como testar o fluxo novo (manhã)
1. Suba tudo como abaixo e abra http://localhost:3000/cadastro → crie uma conta (ex.: "Pizzarias").
2. Explore **Configurações** (unidades, aparência, equipe, módulos) e **Itens**.
3. Console (somente API por enquanto): `GET /api/v1/console/tenants` exige token com `scope=platform`.

### Ambiente encontrado
- .NET SDK 8.0.404 e 9.0.101 (sem .NET 10). Usando `net9.0`: ver [ADR-007](adr/ADR-007-dotnet-9-temporario.md).
- Node 22.12, pnpm 10.10, Docker 27.4, Git 2.47.
- **Já existe um PostgreSQL nativo do Windows na porta 5432.** O PostgreSQL do projeto (Docker) roda na **porta 5433**.

### Como rodar tudo (manhã)
```powershell
docker compose -f infra/docker-compose.yml up -d
cd backend
dotnet run --project src/Host/Mawi.Api -- migrate
dotnet run --project src/Host/Mawi.Api -- seed --tenant 0193a000-0000-7000-8000-000000000001 --profile pizzaria
dotnet run --project src/Host/Mawi.Api --no-launch-profile --urls http://localhost:5080
```
Em outro terminal:
```powershell
cd frontend
pnpm install
pnpm --filter @mawi/backoffice dev
```
Abra http://localhost:3000/cadastro para criar uma conta (o login de desenvolvimento foi removido; agora o login é real).
Documentação da API (Scalar): http://localhost:5080/scalar/v1 · Storybook: `pnpm --filter @mawi/ui storybook`.

### Testes (todos passando)
| Suíte | Qtde | Observação |
|---|---|---|
| Backend — SharedKernel (unidade) | 44 | CPF, CNPJ alfanumérico, telefone, CEP, Money (rateio, divisão de conta), Result |
| Backend — Application (unidade) | 3 | Dispatcher, validação → erros por campo |
| Backend — Arquitetura (NetArchTest) | 28 | Camadas e dependências entre os 6 módulos |
| Backend — Infrastructure (PostgreSQL real) | 10 | Filtro global, **RLS** (mesmo ignorando o filtro, sem tenant, INSERT de outro tenant), concorrência xmin, eventos, Outbox com repetição |
| Backend — API (integração) | 97 | Template, Identity, Platform, Organization; **isolamento de todo endpoint**; **RLS em toda tabela** (exceções no ADR-008) |
| Backend — unidade dos módulos | 70 | Identity (26), Platform (20), Catalog (17), Organization (7) |
| Frontend — Vitest | 33 | utils, i18n/terminologia, tema/contraste WCAG, componentes, cliente HTTP, host da loja, fila offline do PDV |
| Frontend — E2E Playwright | 16 | Cadastro pelo assistente, login, senha errada, itens, equipe, módulos — celular (WebKit) e desktop |
| Builds | — | 4 apps Next.js + Storybook compilando; `turbo lint typecheck test` 24/24 |

### O que foi construído (commits)
1. `docs:` especificação SDD.
2. `feat(shared-kernel)`: solução .NET, value objects brasileiros, docker-compose com papéis `mawi_app`/`mawi_migrator`.
3. `feat(application)`: dispatcher próprio (sem MediatR), behaviors.
4. `feat(infrastructure)`: DbContext por módulo, multi-tenancy (filtro + RLS + validação), Outbox.
5. `feat(web)`: host da API, JWT, permissões, módulos, idempotência, S3, SignalR, rate limit, OpenAPI/Scalar, módulo **Template** (modelo para copiar), testes de API.
6. `test(architecture)`: regras NetArchTest.
7. `feat(platform)`: Worker + Quartz com contexto de tenant, comando `seed`, CI (GitHub Actions), Renovate, gitleaks, scripts de backup/restauração (testados), licença.
8. `feat(frontend)`: monorepo pnpm/Turbo, `@mawi/utils`, `@mawi/i18n` (terminologia por perfil), `@mawi/ui` (design system MUI white label).
9. `feat(backoffice)`: Next.js com BFF (cookie HttpOnly), cliente da API **gerado do OpenAPI** (orval), tela de Itens ponta a ponta.
10. `feat(frontend)`: storefront (loja por host), PDV PWA com fila offline idempotente, console.
11. `test(e2e)`: Playwright.
12. `feat(ui)`: Storybook com addon de acessibilidade.

## Pendências e decisões para você
| Item | Por quê | Ação sugerida |
|---|---|---|
| **.NET 10** | Não instalado | Instale o SDK 10 e siga o ADR-007 (troca de 1 linha + pacotes) |
| **OpenTelemetry** | A versão sem vulnerabilidades (1.21) exige .NET 10; as anteriores têm alertas de segurança | Reativar junto com o upgrade para .NET 10 |
| F0-PR-01..06 | Decisões de negócio (nome, PSP, fiscal, hospedagem, WhatsApp, pilotos) | Ver docs/90 F0 |
| F0-OP-03/06/07 | Dependem de repositório remoto/nuvem | Quando criar o GitHub e o ambiente de staging |
| Login real | ✅ Feito na F1 | — |

## Decisões técnicas tomadas sozinho (revise)
- Imagens: SkiaSharp (MIT) em vez de ImageSharp (licença comercial acima de US$ 1 mi/ano). Em Linux usa `SkiaSharp.NativeAssets.Linux.NoDependencies`.
- Cota de arquivos: 1 GB por tenant por configuração até os planos terem limite de armazenamento.
- **ADR-008**: tabelas globais sem RLS por tenant (cadastro de tenants, usuários, refresh tokens, outbox) — isolamento por código + testes.
- Os IDs são sempre gerados pela aplicação (UUID v7): o EF nunca trata chave preenchida como registro existente.
- Planos sugeridos: Essencial R$ 99 (1 módulo), Profissional R$ 199 (3), Completo R$ 399 (6) — **valores provisórios**, ajuste em `BusinessCatalog.Plans`.

## Bloqueios durante a noite
- **MinIO**: a imagem `minio/minio` não existe mais no Docker Hub (nem no quay.io sem login). Troquei o storage local por **SeaweedFS** (Apache 2.0, compatível com S3) no `infra/docker-compose.yml`, serviço `storage`, mesma porta 9000 e mesmas credenciais; o bucket é criado pela API no primeiro envio. Suba com `docker compose -f infra/docker-compose.yml -p mawi up -d storage`.
- Nenhum bloqueio que impedisse o progresso. Ajustes feitos: porta do PostgreSQL (5433), OpenTelemetry adiado.

## Próximo: F1 — Plataforma, Identidade e Organização
Ordem planejada: módulo Identity (usuários, senha, JWT, refresh rotativo, papéis/permissões, PIN) → Platform (tenants, planos, módulos, domínios, perfis, cadastro público) → Organization (empresa, unidades, horários, campos personalizados) → telas de login real, onboarding e configurações.
