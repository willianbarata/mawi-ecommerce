# Registro de Decisões de Arquitetura (ADR)

Use o modelo em [../templates/adr.md](../templates/adr.md). Numeração sequencial, um arquivo por decisão: `ADR-001-psp-mvp.md`.

## Decisões já tomadas na especificação (formalizar como ADR na F0)

| ADR | Decisão | Status | Referência |
|---|---|---|---|
| ADR-000a | Monólito modular com DDD e Clean Architecture por módulo | Aceita | [10 §1](../10-arquitetura.md) |
| ADR-000b | Multi-tenant com banco compartilhado + `tenant_id` + RLS do PostgreSQL | Aceita | [10 §6](../10-arquitetura.md) |
| ADR-000c | .NET 10 + Next.js + MUI + PostgreSQL | Aceita | [10 §3](../10-arquitetura.md) |
| ADR-000d | Dispatcher próprio no lugar do MediatR; mapeamento manual; sem bibliotecas com licença comercial | Aceita | [10 §12](../10-arquitetura.md) |
| ADR-000e | Integrações externas (PSP, fiscal, WhatsApp, frete) atrás de portas/adaptadores | Aceita | [10 §1 A10](../10-arquitetura.md) |

## Decisões pendentes (F0)

| ADR | Decisão a tomar |
|---|---|
| ADR-001 | PSP do MVP (Asaas × Mercado Pago × Efí) |
| ADR-002 | Provedor fiscal (Focus NFe × PlugNotas × Nuvem Fiscal) |
| ADR-003 | Hospedagem e banco gerenciado |
| ADR-004 | SSL para domínios próprios (Cloudflare for SaaS × Caddy on-demand TLS) |
| ADR-005 | Gerador do cliente de API (orval × openapi-typescript) |
| ADR-006 | Biblioteca de PDF (QuestPDF × HTML + Playwright) |
- [ADR-009 — Busca textual sob Row-Level Security](ADR-009-busca-com-rls.md)
