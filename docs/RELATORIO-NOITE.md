# Relatório do desenvolvimento autônomo

Atualizado a cada iteração. **Commits apenas locais** (nenhum remote configurado, nada enviado).

## Status: F0 (fundação técnica) CONCLUÍDA ✅ — iniciando F1

### Ambiente encontrado
- .NET SDK 8.0.404 e 9.0.101 (sem .NET 10). Usando `net9.0`: ver [ADR-007](adr/ADR-007-dotnet-9-temporario.md).
- Node 22.12, pnpm 10.10, Docker 27.4, Git 2.47.
- **Já existe um PostgreSQL nativo do Windows na porta 5432.** O PostgreSQL do projeto (Docker) roda na **porta 5433**.

### Como rodar tudo (manhã)
```powershell
docker compose -f infra/docker-compose.yml up -d
cd backend
dotnet run --project src/Host/Orbe.Api -- migrate
dotnet run --project src/Host/Orbe.Api -- seed --tenant 0193a000-0000-7000-8000-000000000001 --profile pizzaria
dotnet run --project src/Host/Orbe.Api --no-launch-profile --urls http://localhost:5080
```
Em outro terminal:
```powershell
cd frontend
pnpm install
pnpm --filter @orbe/backoffice dev
```
Abra http://localhost:3000 → login de desenvolvimento (o tenant demo já vem preenchido) → **Itens**.
Documentação da API (Scalar): http://localhost:5080/scalar/v1 · Storybook: `pnpm --filter @orbe/ui storybook`.

### Testes (todos passando)
| Suíte | Qtde | Observação |
|---|---|---|
| Backend — SharedKernel (unidade) | 44 | CPF, CNPJ alfanumérico, telefone, CEP, Money (rateio, divisão de conta), Result |
| Backend — Application (unidade) | 3 | Dispatcher, validação → erros por campo |
| Backend — Arquitetura (NetArchTest) | 8 | Camadas e dependências entre módulos |
| Backend — Infrastructure (PostgreSQL real) | 10 | Filtro global, **RLS** (mesmo ignorando o filtro, sem tenant, INSERT de outro tenant), concorrência xmin, eventos, Outbox com repetição |
| Backend — API (integração) | 14 | CRUD, 401/403, ProblemDetails, idempotência, **cobertura de isolamento de todo endpoint**, **RLS em toda tabela** |
| Frontend — Vitest | 33 | utils, i18n/terminologia, tema/contraste WCAG, componentes, cliente HTTP, host da loja, fila offline do PDV |
| Frontend — E2E Playwright | 6 | Login, rota protegida, criar item, validação — celular (WebKit) e desktop (Chromium) |
| Builds | — | 4 apps Next.js + Storybook compilando; `turbo lint typecheck test` 24/24 |

### O que foi construído (commits)
1. `docs:` especificação SDD.
2. `feat(shared-kernel)`: solução .NET, value objects brasileiros, docker-compose com papéis `orbe_app`/`orbe_migrator`.
3. `feat(application)`: dispatcher próprio (sem MediatR), behaviors.
4. `feat(infrastructure)`: DbContext por módulo, multi-tenancy (filtro + RLS + validação), Outbox.
5. `feat(web)`: host da API, JWT, permissões, módulos, idempotência, S3, SignalR, rate limit, OpenAPI/Scalar, módulo **Template** (modelo para copiar), testes de API.
6. `test(architecture)`: regras NetArchTest.
7. `feat(platform)`: Worker + Quartz com contexto de tenant, comando `seed`, CI (GitHub Actions), Renovate, gitleaks, scripts de backup/restauração (testados), licença.
8. `feat(frontend)`: monorepo pnpm/Turbo, `@orbe/utils`, `@orbe/i18n` (terminologia por perfil), `@orbe/ui` (design system MUI white label).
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
| Login real | O login atual é **só de desenvolvimento** (rota desativada em produção) | Implementado na F1 (Identity) |

## Bloqueios durante a noite
- Nenhum bloqueio que impedisse o progresso. Ajustes feitos: porta do PostgreSQL (5433), OpenTelemetry adiado.

## Próximo: F1 — Plataforma, Identidade e Organização
Ordem planejada: módulo Identity (usuários, senha, JWT, refresh rotativo, papéis/permissões, PIN) → Platform (tenants, planos, módulos, domínios, perfis, cadastro público) → Organization (empresa, unidades, horários, campos personalizados) → telas de login real, onboarding e configurações.
