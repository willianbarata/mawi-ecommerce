# 50 — Frontend, UX/UI e Design System

Status: Rascunho v0.1 · 2026-11-24

## 1. Stack

| Item | Escolha |
|---|---|
| Framework | **Next.js** (versão estável atual, **App Router**, React Server Components) + **React 19** + **TypeScript** estrito |
| UI | **MUI (Material UI) v7+** + `@mui/material-nextjs` (`AppRouterCacheProvider`) + Emotion |
| Componentes avançados | **MUI X Community** (MIT): DataGrid, Date/Time Pickers, Charts, TreeView. Pro/Premium só por decisão (ADR) |
| Ícones | `@mui/icons-material` (Material Symbols Rounded) |
| Dados do servidor | **TanStack Query** (cache, revalidação, *optimistic updates*) sobre o cliente gerado do OpenAPI |
| Formulários | **React Hook Form** + **Zod** (schemas compartilhados) + máscaras (`react-imask`) |
| Estado local | Estado do React + **Zustand** apenas para estado de UI global (carrinho do PDV, preferências) |
| Datas | `date-fns` + `date-fns-tz` (locale pt-BR) |
| Tempo real | `@microsoft/signalr` |
| Offline | Service Worker (Serwist) + **Dexie** (IndexedDB) nos apps `pos` |
| i18n | `next-intl` (pt-BR; preparado para es/en) + camada de **terminologia por perfil** |
| Monorepo | **pnpm workspaces + Turborepo** |
| Qualidade | ESLint (flat config) + Prettier + TypeScript `strict` + `knip` (código morto) |
| Testes | **Vitest** + Testing Library + **MSW** (mocks de API) + **Playwright** (E2E) + **Storybook** (catálogo e testes visuais/a11y) |

## 2. Aplicações

| App | Domínio | Renderização | Público |
|---|---|---|---|
| `backoffice` | `app.mawi.app` | Client-heavy (CSR com RSC para shell), autenticado | Dono, gerente, equipe |
| `storefront` | `*.mawi.app` + domínios próprios | **SSR/ISR**, SEO, performance máxima | Cliente final (loja, cardápio, agenda, links públicos) |
| `pos` | `pdv.mawi.app` | PWA instalável, **offline-first** | Caixa, garçom, KDS, técnico, entregador, painel de senhas |
| `console` | `console.mawi.app` | CSR, autenticado (super admin, MFA obrigatório) | Você e sua equipe |

- `storefront` usa **middleware** do Next.js para resolver o tenant pelo `host` e reescrever para `/[tenant]/...`, com cache por tenant (*tags* de revalidação `tenant:{id}:product:{id}`).
- Autenticação no `backoffice`/`console`: padrão **BFF** — *route handlers* do Next guardam tokens em cookie `HttpOnly` e repassam as chamadas para a API; o navegador nunca vê o JWT.
- `pos`: token de dispositivo + sessão do operador (PIN), guardados de forma segura no dispositivo; chama a API diretamente (precisa funcionar offline).

## 3. Design system (`packages/ui`)

### 3.1 Tokens e tema white label
- Tema base criado com `createTheme({ cssVariables: true, colorSchemes: { light, dark } })`.
- **Por tenant**: `primary`, `secondary`, logo, fonte (lista curada: Inter, Poppins, Nunito, Montserrat, Roboto), raio de borda (0/8/16), densidade. O tema é montado em tempo de execução a partir de `GET /me/context` (backoffice) ou `GET /public/store` (storefront).
- Contraste garantido: ao escolher a cor, o sistema calcula `contrastText` e **bloqueia combinações abaixo de WCAG AA (4,5:1)**, sugerindo um tom ajustado.
- **Cores a partir de uma imagem** (loja virtual → Aparência): logo, foto de perfil ou print viram uma sugestão de paleta já com contraste. A leitura é no navegador, sem enviar o arquivo, e nada muda até salvar.
- **Logo e ícone são enviados como arquivo** (finalidade `logo`), nunca por URL digitada. O tema guarda o endereço permanente `/api/v1/public/files/{id}`, que redireciona para o link assinado do storage. Os banners usam o mesmo envio (`size=large`, até 1200 px) e também aceitam um link colado.
- Prévias de marca dentro do painel usam `MawiThemePreview`: um `MawiThemeProvider` aninhado herda as variáveis CSS do painel e mostra a cor errada.
- Cores semânticas fixas (não personalizáveis): `success`, `warning`, `error`, `info`, cores de status (pedido, OS, agenda, mesa) consistentes em todos os apps.
- Escala de espaçamento 4/8 px; tipografia com escala responsiva (`responsiveFontSizes`).
- Modo escuro: disponível no backoffice e **padrão no KDS**.

### 3.2 Breakpoints e *mobile-first*

| Breakpoint | Largura | Alvo |
|---|---|---|
| `xs` | 0–599 | Celular (alvo principal de design: **360 × 640**) |
| `sm` | 600–899 | Celular grande/tablet retrato |
| `md` | 900–1199 | Tablet paisagem / notebook pequeno (PDV em tablet) |
| `lg` | 1200–1535 | Desktop |
| `xl` | 1536+ | Monitores grandes / TV do KDS |

Regras:
- Desenhar primeiro em `xs`; cada tela precisa de layout aprovado em `xs` e `lg`.
- Área de toque mínima **48 × 48 px**; ações primárias alcançáveis com o polegar (barra inferior).
- Nada de *hover* como única forma de revelar ações.
- Teclado virtual: `inputMode` correto (`numeric`, `decimal`, `tel`, `email`), `enterKeyHint`, sem zoom em inputs (fonte ≥ 16 px).

### 3.3 Layout (AppShell do backoffice)

| Elemento | Celular (`xs/sm`) | Desktop (`md+`) |
|---|---|---|
| Navegação principal | **Bottom navigation** com 4 atalhos do perfil + "Mais" (menu completo em *drawer*) | **Drawer lateral** recolhível com grupos por módulo |
| Cabeçalho | Título da página + ação contextual + busca (ícone) | Busca global (Ctrl+K), unidade ativa, notificações, avatar |
| Ação principal | **FAB** (ex.: "+ Venda", "+ Agendamento") | Botão primário no cabeçalho da página |
| Listas | **Cards** com informações-chave e *swipe actions* | **DataGrid** com colunas configuráveis |
| Formulários | Tela cheia, uma coluna, barra de ações fixa no rodapé | Drawer lateral ou página em 2 colunas |
| Filtros | *Bottom sheet* | Barra de filtros inline + chips |
| Detalhe | Página com abas roláveis | Painel mestre-detalhe (lista + detalhe lado a lado) |

Menus montados dinamicamente a partir dos **módulos ativos + permissões + terminologia** do usuário.

### 3.4 Componentes do design system (lista inicial)

**Estrutura:** `AppShell`, `PageHeader`, `PageContainer`, `Section`, `ResponsiveDialog` (Dialog no desktop, tela cheia/bottom sheet no celular), `BottomSheet`, `SplitView`, `StickyActionBar`, `EmptyState`, `ErrorState`, `LoadingSkeleton`, `OfflineBanner`.
**Dados:** `ResponsiveList` (DataGrid ↔ cards com a mesma definição de colunas), `FilterBar`, `SearchField` (com debounce e leitor de código), `StatCard`, `KpiRow`, `Timeline`, `StatusChip` (cores por domínio), `KanbanBoard` (arrastar no desktop, lista agrupada no celular), `CalendarView` (dia/semana/mês por recurso).
**Formulário:** `FormTextField`, `MoneyField` (BRL com centavos digitando da direita), `QuantityField` (decimal + unidade), `CpfCnpjField` (máscara + validação), `PhoneField` (WhatsApp), `CepField` (preenche endereço), `AddressForm`, `DateField`/`TimeField`/`DateRangeField`, `ImageUploader` (câmera, recorte, ordenação), `ColorPicker` (com checagem de contraste), `CustomFieldsRenderer` (renderiza campos personalizados do tenant), `SignaturePad`, `PinPad`, `NumericKeypad` (PDV).
**Comércio:** `ProductCard`, `VariantSelector` (grade), `ModifierGroupPicker`, `PizzaBuilder`, `CartDrawer`, `PriceTag` (de/por, parcelamento, Pix), `PixPayment` (QR + copia e cola + contador + status), `OrderStatusTracker`.
**Feedback:** `Toast` (notistack ou Snackbar), `ConfirmDialog`, `SupervisorAuthDialog` (PIN do gerente), `PermissionGate`, `ModuleGate`.

Todo componente tem: story no Storybook (estados: padrão, carregando, vazio, erro, desabilitado, celular), teste de acessibilidade automático (axe) e documentação de uso.

## 4. Padrões de UX (obrigatórios)

1. **Estados completos** em toda tela: carregando (skeleton, não spinner de tela cheia), vazio (com ação: "Cadastre seu primeiro produto"), erro (com "tentar de novo"), sem permissão, módulo não contratado (com "conheça o módulo"), offline.
2. **Feedback imediato:** *optimistic update* em ações simples (mover card, marcar pronto); toast com **desfazer** em exclusões e arquivamentos.
3. **Confirmação só para o irreversível** (cancelar nota, excluir definitivamente). Para o resto, desfazer.
4. **Formulários:** validação ao sair do campo, mensagem de erro em português claro abaixo do campo, rolar até o primeiro erro, salvar rascunho automático em formulários longos, botão primário sempre visível.
5. **Busca universal** (Ctrl+K / ícone): clientes, produtos, pedidos, OS, placas, IMEI, telas e ações ("nova venda").
6. **Velocidade percebida:** prefetch de rotas e dados prováveis; listas virtualizadas acima de 100 itens; imagens com `next/image` e tamanhos corretos.
7. **Linguagem:** termos do perfil (terminologia), frases curtas, sem jargão técnico ("Nota fiscal rejeitada: o NCM do item Coca-Cola 2L está inválido. Corrigir item").
8. **Formatação brasileira:** `R$ 1.234,56`, `24/11/2026`, `14:30`, CPF `123.456.789-09`, telefone `(11) 98765-4321`, CEP `01001-000`.
9. **Acessibilidade WCAG 2.2 AA:** contraste, foco visível, navegação por teclado completa (essencial no PDV), `aria-label` em ícones, leitores de tela nos fluxos públicos.
10. **Onboarding contextual:** checklist de ativação no painel, dicas na primeira visita de cada módulo, dados de exemplo removíveis com um clique.

## 5. Padrões por app

**Storefront (cliente final)**
- Carrinho em *drawer*, checkout de uma página, botão de WhatsApp flutuante, barra inferior com carrinho no cardápio.
- Performance (RN-STF-03): RSC para catálogo, JS mínimo nas páginas de listagem, imagens WebP/AVIF, fontes com `next/font`.
- Cardápio: categorias em abas fixas no topo com *scroll spy*; produto abre em *bottom sheet* no celular.

**PDV**
- Totalmente operável por teclado (atalhos visíveis) **e** por toque.
- Foco sempre no campo de leitura; som de confirmação de leitura e de erro.
- Fonte e alvos maiores; contraste alto; nenhuma animação que atrase a operação.

**App do garçom / técnico / entregador**
- Uma mão, polegar: ações na metade inferior.
- Funciona offline com indicador de sincronização.
- Login rápido por PIN.

**KDS**
- TV/tablet em paisagem, modo escuro, fonte grande, toque em cards grandes, alerta sonoro, sem rolagem horizontal.

## 6. Estrutura de pastas (app Next.js)

```
apps/backoffice/src/
├─ app/
│  ├─ (auth)/login/page.tsx
│  ├─ (app)/layout.tsx              # AppShell + providers + guarda de sessão
│  ├─ (app)/[module]/...            # rotas por módulo: catalog, sales, crm, scheduling...
│  └─ api/                          # BFF: auth, proxy para a API
├─ features/                        # por módulo/funcionalidade
│  └─ catalog/
│     ├─ components/                # ProductForm, ProductList...
│     ├─ hooks/                     # useProducts, useCreateProduct (TanStack Query)
│     ├─ schemas/                   # Zod
│     └─ __tests__/
├─ lib/                             # auth, api, signalr, permissões, terminologia
└─ providers/                       # Theme, Query, Intl, Session
```

## 7. Integração com a API
- `packages/api-client` gerado do OpenAPI (orval): tipos + funções + hooks TanStack Query. **Proibido** chamar `fetch` manual para a API.
- Erros `ProblemDetails` mapeados para erros de campo do React Hook Form automaticamente (`errors[campo]`).
- Chaves de cache padronizadas por módulo; invalidação por eventos SignalR (ex.: `OrderStatusChanged` invalida `['sales','orders']`).
- Envio de `Idempotency-Key` automático nos POSTs marcados.

## 8. Telas-padrão (*templates*) a construir primeiro
1. **Lista** (ResponsiveList + filtros + busca + ações em massa + paginação).
2. **Formulário** (seções, validação, rascunho, barra de ações).
3. **Detalhe** com abas e linha do tempo.
4. **Kanban** (pedidos, OS, funil).
5. **Calendário** (agenda).
6. **Painel** (KPIs + gráficos + atalhos).
7. **Assistente** (wizard em passos: onboarding, nova OS, campanha).
8. **Configurações** (lista de seções + formulário).

Todo módulo novo **reutiliza** esses modelos. Uma tela fora do padrão precisa de justificativa na spec.

## 9. Processo de design
- Protótipos de baixa fidelidade das telas-chave de cada módulo antes do código (Figma ou o próprio Storybook).
- Teste rápido de usabilidade com 3–5 usuários reais do segmento a cada módulo (ex.: 1 garçom, 1 caixa, 1 dono).
- Métricas de UX no produto: tempo até a 1ª venda, taxa de abandono do checkout, tempo médio de uma venda no PDV, erros de formulário mais frequentes.

## 10. Convenções de código frontend
- Componentes em `PascalCase.tsx`, hooks `useCamelCase.ts`, um componente por arquivo.
- Server Components por padrão; `"use client"` só onde há interatividade.
- Sem `any`; tipos vêm do `api-client`.
- Estilos via `sx` e `styled` do MUI usando tokens do tema; **nada de cores hexadecimais soltas** nos componentes (lint).
- Textos sempre via `next-intl` (nenhum texto fixo em componente — lint).
- Testes junto da funcionalidade (`__tests__`), nomeados pelo comportamento: `"mostra troco quando o pagamento em dinheiro é maior que o total"`.
