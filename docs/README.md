# Orbe — Especificação da Plataforma (Spec-Driven Development)

> **Orbe** é o nome-código provisório da plataforma. Troque quando definir a marca comercial
> (o nome aparece em namespaces .NET e pacotes do frontend; a troca é um "find & replace" no início do projeto).

Plataforma SaaS **multi-tenant, modular e white label** para pequenos e médios negócios brasileiros:
varejo, alimentação, serviços com agenda, saúde, oficinas/assistências, serviços em campo, locação,
educação, serviços profissionais e distribuição.

**Stack:** .NET 10 (backend) · Next.js + React + MUI (frontend) · PostgreSQL (banco).

---

## Como usar esta documentação (fluxo SDD)

Spec-Driven Development = **nada é implementado sem spec aprovada**. A spec é a fonte da verdade;
o código é a consequência. Fluxo de cada funcionalidade:

```
1. SPEC     → copiar templates/spec-funcionalidade.md, preencher requisitos e critérios de aceite
2. REVISÃO  → dono do produto aprova (status: Aprovada)
3. PLANO    → seção "Plano técnico" da spec: agregados, endpoints, eventos, telas, migrações
4. TAREFAS  → quebrar em itens do checklist (docs/90-roadmap-checklists.md)
5. CÓDIGO   → implementar + testes (a spec dita os testes: cada critério de aceite vira ≥1 teste)
6. VERIFICAR→ Definition of Done (docs/60-testes-qualidade-rotinas.md) + atualizar a spec se algo mudou
```

Regra de ouro: **se o código divergir da spec, ou a spec é atualizada (decisão consciente) ou o código é corrigido.**

---

## Índice

| # | Documento | Conteúdo |
|---|---|---|
| 00 | [Visão do produto](00-visao-produto.md) | Problema, proposta, modelo de negócio, planos, princípios |
| 01 | [Segmentos e perfis de negócio](01-segmentos-perfis.md) | Os ~200 tipos de cliente agrupados em 12 perfis, módulos e cobertura |
| 10 | [Arquitetura](10-arquitetura.md) | Monólito modular, DDD, multi-tenancy, stack, estrutura de pastas, padrões |
| 11 | [Convenções de código](11-convencoes.md) | Nomenclatura, API, banco, Git, glossário PT→EN |
| 20 | [Núcleo da plataforma](20-nucleo.md) | Plataforma, identidade, empresa, catálogo, estoque, clientes, vendas, pagamentos, fiscal, financeiro, notificações, arquivos, auditoria |
| 21 | [CRM](21-crm.md) | Cliente 360, funil, tarefas, campanhas, fidelidade |
| 30 | [E-commerce](30-ecommerce.md) | Loja virtual white label, checkout, frete, SEO |
| 31 | [Cardápio digital e restaurante](31-cardapio-restaurante.md) | Cardápio, delivery, mesas, comandas, garçom, KDS, impressão |
| 32 | [Agendamento](32-agendamento.md) | Serviços, profissionais, recursos, agenda online, pacotes, comissões |
| 33 | [PDV](33-pdv.md) | Caixa, venda rápida, NFC-e, offline, autopeças, balança |
| 34 | [Ordem de serviço](34-ordem-servico.md) | OS de balcão e em campo, orçamento, aprovação, garantia, contratos |
| 40 | [Módulos futuros](40-modulos-futuros.md) | Locação/reservas, recorrência, turmas, hospedagem, B2B, IA, marketplaces |
| 50 | [Frontend, UX/UI e design system](50-frontend-ux.md) | Apps Next.js, MUI, mobile-first, white label de tema, padrões de tela |
| 60 | [Testes, qualidade e rotinas](60-testes-qualidade-rotinas.md) | Pirâmide de testes, CI/CD, DoD, segurança, LGPD, rotinas operacionais |
| 90 | [Roadmap e checklists](90-roadmap-checklists.md) | Fases do início ao fim com todas as tarefas de backend, frontend e testes |
| — | [templates/](templates/) | Modelos de spec de funcionalidade e de ADR |
| — | [adr/](adr/) | Registro de decisões de arquitetura |

---

## Status dos documentos

| Status | Significado |
|---|---|
| `Rascunho` | Em discussão, não implementar |
| `Aprovada` | Pode virar tarefa e código |
| `Implementada` | Código em produção conforme spec |
| `Obsoleta` | Substituída (manter link para a nova) |

Todos os documentos desta pasta começam como **Rascunho v0.1 (2026-11-24)**.
