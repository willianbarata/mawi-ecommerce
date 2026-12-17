# 60 — Testes, Qualidade e Rotinas

Status: Rascunho v0.1 · 2026-11-24

## 1. Estratégia de testes (pirâmide)

```
                 ▲  E2E (Playwright) — fluxos críticos de negócio          ~5%
                ▲▲  Contrato/API + isolamento de tenant                    ~15%
              ▲▲▲▲  Integração (Testcontainers: PostgreSQL/Redis reais)     ~25%
          ▲▲▲▲▲▲▲▲  Unidade (domínio, handlers, componentes, hooks)         ~55%
```

| Tipo | Ferramentas | O que cobre | Onde roda |
|---|---|---|---|
| **Unidade — domínio** | xUnit, Shouldly, Bogus | Agregados, value objects, regras (RN-*), cálculos (preço, pizza, troco, rateio, slots de agenda, comissão) | Todo push |
| **Unidade — aplicação** | xUnit + fakes | Handlers, validadores, autorização | Todo push |
| **Arquitetura** | NetArchTest | Regras de dependência entre camadas e módulos ([10 §4.1](10-arquitetura.md)); entidades com `TenantId`; *handlers* `sealed` | Todo push |
| **Integração** | `WebApplicationFactory` + **Testcontainers** (PostgreSQL, Redis) + Respawn | Endpoints de ponta a ponta no backend, EF/migrações, RLS, Outbox, idempotência, concorrência | Todo PR |
| **Isolamento de tenant** | Suíte própria `Mawi.TenantIsolationTests` | **Todo** endpoint × tenant A/B (descoberta por reflexão). Falha se um endpoint não estiver no relatório | Todo PR (**bloqueante**) |
| **Contrato** | Snapshot do OpenAPI (Verify) + geração do `api-client` | Mudança de contrato não intencional; cliente TS desatualizado | Todo PR |
| **Integrações externas** | WireMock.Net / adaptadores *fake* + testes contra **sandbox** do PSP/fiscal | Adaptadores de pagamento, fiscal, WhatsApp, frete | PR (fake) + noturno (sandbox) |
| **Frontend — unidade/componente** | Vitest + Testing Library + MSW | Componentes, hooks, formulários, formatação | Todo push |
| **Frontend — visual/a11y** | Storybook + test-runner + axe | Estados dos componentes, acessibilidade | Todo PR |
| **E2E** | Playwright (Chromium + WebKit mobile) | Fluxos críticos (abaixo) em ambiente efêmero com docker-compose | Todo PR (smoke) + noturno (completo) |
| **Carga** | k6 | Checkout, cardápio público, slots de agenda, PDV em lote, webhooks | Antes de cada release maior + mensal |
| **Segurança** | OWASP ZAP (baseline), `dotnet list package --vulnerable`, `pnpm audit`, CodeQL, gitleaks | Vulnerabilidades, segredos expostos | PR + semanal |
| **Mutação** (opcional) | Stryker.NET | Qualidade dos testes de domínio crítico (preço, fiscal, caixa) | Mensal |

### 1.1 Regras
- Cada **critério de aceite (CA-*)** das specs vira pelo menos um teste automatizado com o ID no nome:
  `CA_POS_01_troco_correto_para_pagamento_em_dinheiro`.
- Cobertura mínima: **domínio 90%**, aplicação 80%, frontend `features/` 70%. Cobertura é piso, não objetivo.
- Teste de integração usa **PostgreSQL real** (nunca InMemory/SQLite).
- Dados de teste com *builders* (`OrderBuilder.WithItems(3).Paid()`) e Bogus em pt-BR (CPF/CNPJ válidos).
- Testes determinísticos: `IClock` fixo, IDs controlados, sem `Thread.Sleep` (esperas por condição).
- Teste instável (*flaky*) é tratado como bug: corrigir ou colocar em quarentena em até 24 h.

### 1.2 Fluxos E2E críticos (lista inicial)
1. Cadastro → onboarding com perfil → primeira venda no PDV.
2. Login, troca de tenant e verificação de isolamento visual.
3. E-commerce: navegar → carrinho → checkout com Pix (PSP *fake*) → pedido pago no backoffice.
4. Cardápio: pedido delivery com pizza meio a meio → aceite → KDS → saiu para entrega → entregue.
5. Garçom: abrir mesa → lançar itens → dividir conta → fechar com 2 pagamentos.
6. Agendamento online com sinal → confirmação → check-in → conclusão → comissão.
7. PDV: abrir caixa → vendas com múltiplos pagamentos → sangria → fechamento com diferença.
8. PDV offline: vendas sem rede → reconectar → sincronização sem duplicidade.
9. OS: abrir por placa → orçamento → aprovação pelo link público → execução → entrega com NF-e + NFS-e (*fake*).
10. CRM: segmento → campanha → envio (WhatsApp *fake*) respeitando consentimento.

## 2. Definition of Ready (DoR) — antes de começar uma tarefa
- [ ] Spec da funcionalidade com status **Aprovada**.
- [ ] Critérios de aceite claros e testáveis.
- [ ] Telas desenhadas em `xs` e `lg` (ou usando um template padrão sem variação).
- [ ] Dependências (outros módulos, integrações, contas de sandbox) disponíveis.
- [ ] Estimativa e tamanho cabem em até ~3 dias; maior que isso → quebrar.

## 3. Definition of Done (DoD) — para considerar pronta
- [ ] Código segue as convenções ([11](11-convencoes.md)); sem *warnings*.
- [ ] Testes de unidade + integração escritos e passando; CA-* cobertos.
- [ ] Endpoint novo coberto pela suíte de isolamento de tenant.
- [ ] Permissões e verificação de módulo aplicadas.
- [ ] Migração revisada, com RLS para tabelas novas, e reversível quando possível.
- [ ] OpenAPI atualizado e `api-client` regenerado.
- [ ] Telas com todos os estados (carregando, vazio, erro, sem permissão, offline se aplicável), testadas em 360 px e desktop.
- [ ] Acessibilidade: axe sem violações sérias; navegação por teclado ok.
- [ ] Textos em pt-BR via i18n, usando a terminologia do perfil.
- [ ] Logs, métricas e auditoria das ações sensíveis.
- [ ] Spec atualizada se a implementação mudou algo (e status → Implementada).
- [ ] PR revisado (revisão humana ou IA + humano) e CI verde.
- [ ] *Feature flag* configurada se a liberação for gradual.

## 4. Pipeline de CI/CD (GitHub Actions)

```
PR aberto/atualizado
 ├─ backend:  restore → build (warnings = erro) → format check → unit + architecture tests
 │            → integration + tenant isolation (Testcontainers) → cobertura → OpenAPI snapshot
 ├─ frontend: install (pnpm, cache) → lint → typecheck → unit (Vitest) → build (Turbo, cache)
 │            → Storybook test-runner (a11y) → verifica api-client atualizado
 ├─ segurança: gitleaks · dependências vulneráveis · CodeQL · checagem de licenças
 └─ e2e smoke: docker-compose efêmero → Playwright (fluxos 1, 3, 7)
merge na main
 └─ build de imagens Docker (tag = SHA) → deploy automático em STAGING → migrações → smoke E2E
release (tag vX.Y.Z)
 └─ aprovação manual → deploy em PRODUÇÃO (blue/green ou rolling) → migrações → smoke → monitoramento reforçado 1 h
noturno
 └─ E2E completo · testes contra sandboxes (PSP, fiscal) · ZAP baseline · k6 leve
```

### 4.1 Ambientes
| Ambiente | Uso | Dados |
|---|---|---|
| `local` | Desenvolvimento (`docker compose up`: postgres, redis, storage S3 (SeaweedFS), mailpit, seq) | Seed por perfil (`dotnet run -- seed --profile pizzaria`) |
| `ci` | Efêmero por PR | Gerados pelos testes |
| `staging` | Homologação, demonstração para clientes | Tenants de demonstração por perfil; PSP/fiscal em sandbox |
| `production` | Clientes | Reais; acesso restrito e auditado |

### 4.2 Migrações de banco
- Aplicadas por job separado antes do deploy da aplicação (nunca na inicialização da API em produção).
- Padrão **expand → migrate → contract** para mudanças incompatíveis (adiciona coluna nova, migra dados, remove a antiga numa release posterior).
- Toda migração testada em staging com cópia anonimizada do volume de produção antes de releases grandes.

## 5. Observabilidade
- **Logs** estruturados (Serilog → Seq/Loki) com `TenantId`, `UserId`, `CorrelationId`, `Module`.
- **Traces** (OpenTelemetry) de HTTP, EF, Redis, integrações externas.
- **Métricas:** latência p50/p95/p99 por endpoint, taxa de erro, fila do Outbox, falhas de webhook, emissão fiscal (tempo e rejeições), mensagens WhatsApp com falha, vendas offline pendentes de sincronização.
- **Alertas** (canal da equipe): API p95 > 1 s por 5 min; erro 5xx > 1%; Outbox atrasado > 5 min; taxa de rejeição fiscal > 10%; falha de backup; certificado A1 vencendo em 30 dias (aviso ao tenant); disco > 80%.
- **Status page** pública para os clientes.
- **Monitoramento sintético:** checkout e cardápio de um tenant de demonstração a cada 5 min.

## 6. Segurança e LGPD — rotinas
- Inventário de dados pessoais por módulo (o quê, por quê, base legal, retenção).
- Dados sensíveis (saúde) criptografados e com acesso auditado.
- Atendimento ao titular: exportação e anonimização pelo painel (RN-CUS-05).
- Termos de uso e política de privacidade da plataforma; **contrato de operador de dados** (DPA) com os tenants: a plataforma é operadora, o tenant é controlador.
- *Pentest* externo antes do lançamento comercial e anual.
- Plano de resposta a incidentes (quem faz o quê, comunicação à ANPD e aos titulares quando aplicável).
- Revisão trimestral de acessos da equipe à produção.

## 7. Backup e continuidade
- PostgreSQL: backup completo diário + **PITR** (WAL contínuo), retenção de 30 dias, cópia em outra região/provedor.
- Storage de arquivos: versionamento + replicação.
- **Teste de restauração mensal** (restaurar em ambiente isolado e validar contagens): backup não testado não existe.
- RPO alvo ≤ 15 min; RTO alvo ≤ 4 h.
- Exportação de dados por tenant sob demanda (portabilidade).

## 8. Rotinas da equipe

| Frequência | Rotina |
|---|---|
| **Diária** | Revisar alertas e erros novos (Seq/Sentry); fila de suporte; status dos jobs noturnos; PRs abertos > 24 h |
| **Semanal** | Planejamento do ciclo (tarefas do checklist); demo do que foi entregue; atualização de dependências (Renovate) e triagem de vulnerabilidades; revisão de métricas de produto (onboarding, retenção, NPS) |
| **Quinzenal** | Release para produção (ou contínuo quando maduro); retrospectiva curta |
| **Mensal** | Teste de restauração de backup; teste de carga; revisão de custos de infraestrutura e por tenant (fiscal, WhatsApp, storage); atualização das specs com o que mudou; revisão das regras fiscais (mudanças de legislação e da reforma tributária) |
| **Trimestral** | Revisão de acessos; revisão de ADRs; atualização do roadmap com base nos pedidos dos clientes |
| **Anual** | Pentest; revisão de LGPD/DPA; renovação de certificados e contratos com fornecedores |

## 9. Revisão de código (checklist do PR)
- [ ] Faz o que a spec pede (link da spec e dos CA-* no PR).
- [ ] Nenhum acesso a dados sem filtro de tenant; nenhum SQL atravessando módulos.
- [ ] Nenhuma regra de negócio em endpoint/controller ou componente de UI (está no domínio/handler).
- [ ] Erros de negócio com `Result` e código estável.
- [ ] Sem segredos, sem dados pessoais em log.
- [ ] Nova dependência com licença permitida ([10 §12](10-arquitetura.md)).
- [ ] UI responsiva com estados completos.
- [ ] Testes cobrem o caminho feliz **e** os erros.
