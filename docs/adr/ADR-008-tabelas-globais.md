# ADR-008 — Tabelas globais (sem RLS por tenant)

Status: Aceita
Data: 2026-11-25

## Contexto
A regra geral (docs/10 §6) é: toda tabela de negócio tem `tenant_id` e Row-Level Security.
Algumas tabelas, porém, precisam ser lidas **antes** de existir um tenant no contexto ou são o próprio cadastro de tenants.

## Decisão
São globais (marcadas com `[TenantExempt]`, sem filtro global nem RLS):

| Tabela | Motivo |
|---|---|
| `platform.tenants`, `platform.tenant_modules`, `platform.tenant_domains` | São o cadastro de tenants; lidas na resolução de host, no diretório e no console |
| `identity.users` | A mesma pessoa pode trabalhar em vários tenants; o login ocorre antes do tenant |
| `identity.user_tenants` | Índice de login "usuário → tenants" |
| `identity.refresh_tokens` | A renovação de sessão ocorre antes do tenant |
| `*.outbox_messages`, `*.outbox_consumers`, `infra.idempotency_records` | Infraestrutura (o processador restaura o tenant de cada mensagem) |
| `storefront.storefront_domains` | Índice "domínio → empresa/vitrine" para requisições públicas (resolve o tenant pelo host). Só domínio e ids; domínio único na plataforma |
| `payments.payment_link_slugs` | Índice "slug do link de pagamento → empresa" para o cliente abrir o link sem login. Só slug e id da empresa |

## Regra (incidente de 27/11/2026)
Políticas de RLS nunca podem liberar linhas quando não há tenant (`OR current_setting(...) = ''`, `IS NULL`).
Leituras públicas resolvem o tenant por um **índice global mínimo** (acima) e depois consultam com o RLS estrito.
O teste `Toda_tabela_com_tenant_id_tem_rls_forcado` reprova políticas com `OR`/`IS NULL`.

Regras de compensação:
1. Endpoints de tenant que leem tabelas da plataforma **sempre** filtram pelo tenant do token (`ITenantContext`) — nunca por parâmetro do cliente.
2. O console só é acessível com o escopo `platform` no token (`RequirePlatformAdmin`), separado das permissões de tenant (o `*` do proprietário não dá acesso).
3. Os vínculos e papéis por tenant (`identity.memberships`, `identity.roles`) têm RLS normalmente.
4. A suíte `Toda_tabela_com_tenant_id_tem_rls_forcado` mantém uma lista explícita dessas exceções; qualquer nova exceção exige atualizar este ADR.

## Consequências
Isolamento dessas tabelas depende da camada de aplicação e de testes específicos (PlatformEndpointTests, IdentityEndpointTests).
