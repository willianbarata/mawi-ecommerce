# Relatório do desenvolvimento autônomo

Atualizado a cada iteração. Commits apenas locais (nenhum remote configurado).

## Ambiente encontrado
- .NET SDK 8.0.404 e 9.0.101 (sem .NET 10). Usando `net9.0`: ver [ADR-007](adr/ADR-007-dotnet-9-temporario.md).
- Node 22.12, npm 10.9, pnpm 10.10, Docker 27.4, Git 2.47.
- Containers locais: `docker compose -f infra/docker-compose.yml up -d`.

## Feito
| Commit | Conteúdo |
|---|---|
| `docs:` | Especificação SDD completa |
| `feat(shared-kernel)` | Solução .NET, Directory.Build/Packages.props, analisadores, SharedKernel (Entity, AggregateRoot, eventos, Result/Error, Money com rateio e divisão, Percentage, Quantity, Cpf, Cnpj alfanumérico, Phone, Cep, Email, Address, Slug), docker-compose com papéis `orbe_app`/`orbe_migrator` |
| `feat(application)` | Dispatcher próprio (sem MediatR), behaviors de log e validação (FluentValidation → erros por campo), ITenantContext, ICurrentUser, paginação, contratos de eventos |
| `feat(infrastructure)` | ModuleDbContext (schema por módulo, filtro global por tenant inclusive nas entidades filhas, validação de tenant ao salvar, auditoria, xmin, eventos de domínio, Outbox), interceptor que define `app.tenant_id` para RLS, helpers de migração `EnableTenantRls`/`GrantAppAccess`, OutboxProcessor com repetição exponencial e idempotência por handler |

## Testes
- SharedKernel: 43 · Application: 3 · Infrastructure (PostgreSQL real via Testcontainers): 10 — **todos passando**.
- Provas de isolamento: filtro global, RLS mesmo com `IgnoreQueryFilters`, RLS sem tenant, RLS bloqueando INSERT de outro tenant por SQL puro, bloqueio ao salvar agregado de outro tenant.

## Próximos passos
Web/host da API, módulo modelo, testes de arquitetura, suíte de isolamento de endpoints, frontend.

## Bloqueios / pendências para você
- Nenhum até agora.
