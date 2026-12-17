# MAWI — Plataforma SaaS white label multi-tenant

Projeto guiado por **Spec-Driven Development**. A fonte da verdade é a pasta `docs/`. Comece por `docs/README.md`.

## Regras para qualquer implementação
1. Não implemente nada sem spec com status **Aprovada** (`docs/templates/spec-funcionalidade.md`).
2. Siga a ordem e os IDs de tarefa de `docs/90-roadmap-checklists.md`; marque `[x]` ao concluir.
3. Cada critério de aceite `CA-*` vira pelo menos um teste com o ID no nome.
4. Arquitetura: monólito modular, DDD, Clean Architecture por módulo (`docs/10-arquitetura.md`). Um módulo nunca referencia Domain/Application/Infrastructure de outro: só `Contracts`.
5. Multi-tenancy é crítico: toda tabela de negócio tem `tenant_id` + RLS; todo endpoint entra na suíte de isolamento.
6. Código em inglês; textos de tela em pt-BR via i18n com a terminologia do perfil (`docs/11-convencoes.md`).
7. Frontend mobile-first com MUI e componentes de `frontend/packages/ui` (`docs/50-frontend-ux.md`). Nada de cores ou textos fixos nos componentes.
8. Não adicione dependências com licença comercial (MediatR, AutoMapper, MassTransit v9+, FluentAssertions v8+). Veja `docs/10-arquitetura.md` §12.
9. Definition of Done em `docs/60-testes-qualidade-rotinas.md` §3.
10. Se a implementação divergir da spec, atualize a spec (com registro no histórico) ou corrija o código.

## Stack
.NET 10 · ASP.NET Core Minimal APIs · EF Core + Npgsql · PostgreSQL 17+ · Redis · SignalR · Next.js (App Router) · React 19 · TypeScript · MUI v7+ · TanStack Query · React Hook Form + Zod · pnpm + Turborepo · xUnit + Testcontainers · Vitest + Playwright.
