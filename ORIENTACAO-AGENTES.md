# Orientação para continuar o desenvolvimento (ChatGPT / Antigravity)

Projeto **Orbe**: SaaS white label multi-tenant (.NET 9 + Next.js). O Claude Code parou em **27/11/2026**. Este arquivo diz onde as coisas estão e o que fazer a seguir.

## 1. Onde trabalhar
- Pasta: `C:\dev\ecommerce\Ecommerce`. A branch `main` está atualizada e já inclui o trabalho anterior do Antigravity.
- **Antes de começar**, crie uma branch: `git checkout -b feat/<seu-nome>-f3`. Faça commits pequenos (Conventional Commits) e **não faça push** sem o dono pedir.
- A pasta antiga `C:\dev\ecommerce\Ecommerce-antigravity` está **desatualizada**: não use.
- Se dois agentes trabalharem ao mesmo tempo, cada um usa a sua branch e **um módulo diferente** (veja a seção 6).

## 2. Leia antes de codar (obrigatório)
1. `CLAUDE.md`: regras do projeto (spec primeiro, Clean Architecture por módulo, RLS, nada de licença comercial, Definition of Done).
2. `docs/90-roadmap-checklists.md`: a ordem das tarefas. Marque `[x]` ao concluir, com uma nota curta do que ficou de fora.
3. `docs/20-nucleo.md` §20.7 (Vendas), §20.8 (Pagamentos) e §20.10 (Financeiro): a spec do que vem agora.
4. `docs/RELATORIO-CLAUDE.md`: o que foi feito, com os números e os pontos de atenção.
5. `docs/adr/ADR-009-busca-com-rls.md`: um limite conhecido de desempenho.

## 3. Ambiente (Windows desta máquina)
- **Docker:** `docker compose -f infra/docker-compose.yml -p orbe up -d` sobe PostgreSQL (porta **5433**), Redis, SeaweedFS (9000) e Mailpit (1025/8025).
- **.NET 9** (não troque o `TargetFramework`; ver ADR-007). Build: `cd backend` e `dotnet build Orbe.sln` (precisa terminar **sem avisos**).
- **Migrações:** `dotnet run --project backend/src/Host/Orbe.Api -- migrate`
- **pnpm:** o pnpm global (v12) falha. Use **`npx -y pnpm@10.10.0 <comando>`**.
- **API para testar na mão:** publique numa pasta temporária e rode de lá, senão a API em execução trava as DLLs e o `dotnet build` falha:
  `dotnet publish backend/src/Host/Orbe.Api -o <pasta-temp>` e depois, dentro de `backend/src/Host/Orbe.Api`, `ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5080 dotnet <pasta-temp>/Orbe.Api.dll`
- **Painel:** em `frontend/apps/backoffice`, rode `node node_modules/next/dist/bin/next dev --port 3000`. Rodar pelo `npx pnpm` deixa um processo órfão na porta 3000 quando é encerrado.
- **Dados de demonstração:** `node infra/scripts/demo/seed-demo.mjs`. Acessos em `infra/scripts/demo/README.md` (senha `Demo@2026`). O script é idempotente.

## 4. Como o código está organizado (siga o padrão)
- Cada módulo fica em `backend/src/Modules/<Nome>/` com 4 projetos: `Contracts`, `Domain`, `Application` e `Infrastructure`. **O módulo de referência mais recente é `Sales`**: copie a estrutura dele.
- Um módulo fala com outro **só pelos `Contracts`**. Exemplos: `IOrderPayments` (Sales → Payments), `ICatalogQueries`, `IPricingService`, `IInventoryService`, `ICustomerQueries`, `IOrganizationQueries`.
- **Módulo novo:** registre em `backend/src/Host/Orbe.Api/ModuleCatalog.cs` e no `Orbe.Api.csproj`, adicione à solução com `dotnet sln add` e crie o projeto de testes em `backend/tests/Modules/`.
- **Migração:** `dotnet ef migrations add <Nome> --project backend/src/Modules/<M>/Orbe.Modules.<M>.Infrastructure --context <M>DbContext`. Depois, **edite a migração** e acrescente no fim do `Up`:
  `migrationBuilder.EnableTenantRls("<schema>", "<tabela>");` para cada tabela nova, e `migrationBuilder.GrantAppAccess("<schema>");`
  Sem isso o app dá "permission denied for schema".
- **Datas para o banco sempre em UTC** (`ToUniversalTime()`); o Npgsql recusa outros fusos.
- **Trava de concorrência:** use `SELECT ... FOR UPDATE` com `s.xmin` explícito, como em `OrderRepository.NextNumberAsync` e `CouponRepository.GetByCodeForUpdateAsync`.
- **PDF:** use `Orbe.Infrastructure/Documents` (`SimplePdf` + `Barcodes`). Não adicione QuestPDF nem ImageSharp (licença comercial).

## 5. Testes e qualidade (obrigatório antes de cada commit)
- `cd backend` e `dotnet test Orbe.sln`. Hoje passam ~475 testes; o de performance roda só com `ORBE_PERF_TESTS=1`.
- **Todo endpoint novo** entra na suíte de isolamento `backend/tests/Orbe.Api.IntegrationTests/TenantIsolation/TenantIsolationSuite.cs`; o teste de cobertura falha se faltar. Copie os blocos `Sales`, `Quotes`, `Payments` e `Coupons`.
- Cada critério `CA-*` da spec vira um teste com o ID no nome.
- **Frontend:** `cd frontend` e `npx -y pnpm@10.10.0 turbo lint typecheck test` (24/24).
- **Cliente da API (frontend):** depois de mudar endpoints, exporte o OpenAPI e regenere. Não edite o código gerado à mão.
  1. Crie um teste temporário em `backend/tests/Orbe.Api.IntegrationTests` que faça `GET /openapi/v1.json` e grave o arquivo.
  2. Copie o arquivo para `frontend/packages/api-client/openapi.json`, mantendo `servers` = `http://localhost:5080`.
  3. Rode `npx -y pnpm@10.10.0 --filter @orbe/api-client generate` e apague o teste temporário.
- **E2E (Playwright):** já instalado. Suba a API (5080) e o painel (3000) antes e rode com **`--workers=1`**; em paralelo falha por carga da máquina.

## 6. Próximas tarefas (nesta ordem — dá para dividir entre dois agentes)

### Agente A — módulo `sales` (vendas)
1. **F3-BE-04 Trocas e devoluções + vale-troca** (fecha também a F3-BE-03). CA-SAL-03: trocar uma camisa M por G gera devolução + nova venda vinculadas, sem nova cobrança se o valor for igual.
   - Agregado `Return`: itens devolvidos, motivo, destino do estoque (volta ou perda — use `IInventoryService.ReturnAsync`) e reembolso (dinheiro, estorno ou **crédito**).
   - Agregado `StoreCredit`: saldo do cliente, que pode ser usado como forma de pagamento `StoreCredit` no pedido.
   - Telas: "Trocar/Devolver" no detalhe do pedido concluído e o saldo de crédito na ficha do cliente.
2. **F3-BE-05 (falta):** kit baixa o estoque dos **componentes** (RN-CAT-06). O `CatalogItemSnapshot` precisa expor os componentes do kit.
3. **F3-QA-01/02:** CA-SAL-01..03 e testes de concorrência (dois pagamentos simultâneos, estoque disputado).

### Agente B — módulos `finance` e `notifications` (novos)
1. **F3-BE-10 Financeiro básico:** contas financeiras, contas a receber/pagar e lançamento automático das vendas (RN-FIN-01).
   - O pedido pago no **fiado** (`OnAccount`) vira conta a receber.
   - A entrada de mercadoria (`PurchaseEntryPostedIntegrationEvent`) vira conta a pagar.
   - Escute os eventos `OrderPaidIntegrationEvent`, `PaymentConfirmedIntegrationEvent` e `OrderCanceledIntegrationEvent`.
   - Nos testes de API o Outbox está **desligado**. Para testar sem depender dele, ofereça também uma chamada síncrona via contrato, como o Sales faz com o Payments.
2. **F3-BE-11 Notificações:** e-mail por SMTP (Mailpit) e WhatsApp Cloud API atrás de uma interface, **desligado** (a conta Meta ainda não existe). Modelos com variáveis, fila com repetição, opt-out e horário de silêncio.
3. **F3-FE-06** telas do financeiro e **F3-FE-07** configurações de notificações.

### Depois (qualquer agente)
- **F4:** vitrine e e-commerce, conforme `docs/30-ecommerce.md`. O app `frontend/apps/storefront` já resolve a loja pelo host.
- **F5:** cardápio digital e delivery, conforme `docs/31-cardapio-restaurante.md`. O catálogo já tem complementos com preço por soma, maior ou média.
- **F1 pendentes:** F1-BE-14 (acesso de suporte) e F1-FE-10 (seletor de unidade + Ctrl+K). Inclua a correção do erro de *hydration* no `AppShell.tsx` (o botão "Mais" é renderizado só no cliente).

## 7. Decisões que dependem do dono (não trave por causa delas)
- **PSP (F0-PR-02):** hoje existe o `SimulatedPaymentGateway` (módulo `Payments`). O adaptador real implementa `IPaymentGateway` e vem com webhook verificado (RN-PAY-01) e reconciliação (RN-PAY-03).
- **Provedor fiscal, WhatsApp Business e hospedagem:** programe contra uma interface com um adaptador de teste e anote no relatório.

## 8. Ao terminar cada item
- Marque `[x]` no checklist (com nota) e acrescente uma seção ao `docs/RELATORIO-CLAUDE.md` (ou crie `docs/RELATORIO-<agente>.md`): o que foi feito, como testar e as decisões que você tomou sozinho.
- Se for algo visível nos vídeos, inclua no `infra/scripts/demo/seed-demo.mjs` e no roteiro de `infra/scripts/demo/README.md`.
