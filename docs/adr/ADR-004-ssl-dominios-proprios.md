# ADR-004 — SSL para subdomínios e domínios próprios

Status: Proposta (aguarda o domínio da marca — F0-PR-01 — e a conta na Cloudflare; F0-OP-07)
Data: 2026-12-14

## Contexto
A loja e o cardápio são resolvidos pelo host (`frontend/apps/storefront/src/lib/host.ts`):
- `pizzariadojoao.mawi.app` → subdomínio da plataforma;
- `www.pizzariadojoao.com.br` → **domínio próprio** do tenant, resolvido pela API (índice global `storefront_domains`, ADR-008).

Precisamos de HTTPS automático para os dois casos. Isso inclui emitir e renovar o certificado sem intervenção, para centenas ou milhares de domínios de terceiros.

Pendências que este ADR resolve:
- **Domínio próprio sem verificação por DNS** (revisão de 27/11, RELATORIO-CLAUDE): hoje um tenant declara um domínio sem provar que é dono dele;
- `*.mawi.app` com SSL curinga (F0-OP-07);
- proteção da vitrine pública (DDoS, bots) antes dos pilotos.

## Opções consideradas
| Opção | Prós | Contras | Custo |
|---|---|---|---|
| **Cloudflare for SaaS** (custom hostnames) | Certificado emitido e renovado pela Cloudflare, com **validação de propriedade** (TXT ou HTTP) e estado consultável por API. CDN, WAF e proteção contra DDoS para todas as lojas. Nada para operar. O curinga `*.mawi.app` (um nível) já vem no SSL universal da zona | Dependência de um fornecedor na borda. **Domínio raiz** (`pizzariadojoao.com.br` sem `www`) só funciona se o DNS do cliente suportar *CNAME flattening*/ALIAS, ou com o plano Enterprise (*apex proxying*); senão o cliente usa o `www` com redirecionamento. Limite de criação por API nos planos não Enterprise | **100 hostnames incluídos** nos planos Free, Pro e Business; **US$ 0,10 por hostname adicional**/mês; máximo de 50.000. Ex.: 1.000 domínios próprios ≈ US$ 90/mês |
| **Caddy com on-demand TLS** (Let's Encrypt) | Grátis e aberto. Funciona com o domínio raiz por registro A. Sem dependência de fornecedor | Nós operamos: alta disponibilidade do Caddy, **armazenamento compartilhado dos certificados** entre instâncias, endpoint `ask` para não emitir certificado para qualquer domínio apontado (abuso). Limites de taxa do Let's Encrypt. Sem CDN nem WAF | Só a infraestrutura |
| Certificados do provedor de nuvem (ACM + ALB) | Integrado à AWS (ADR-003) | O ALB aceita poucos certificados por listener (cota baixa): não escala para milhares de domínios | — |

## Decisão (proposta)
**Cloudflare for SaaS** na zona da plataforma (`mawi.app`, ou o domínio definido na F0-PR-01):

1. **Subdomínios:** registro curinga `*.mawi.app` com proxy da Cloudflare. O SSL universal cobre um nível (`loja.mawi.app`), que é o formato usado por `host.ts`.
2. **Domínios próprios:** o tenant informa o domínio no painel, e a API cria um *custom hostname* na Cloudflare com validação por TXT. O painel mostra os registros que o cliente precisa criar: `CNAME www → lojas.mawi.app` (a *fallback origin*) e o TXT de propriedade. Uma rotina do Worker consulta o estado até ficar `active`.
3. **Só um domínio `active` resolve loja.** Até a validação, o `storefront_domains` guarda o domínio como pendente, e a vitrine não responde por ele. Isso fecha a pendência de verificação por DNS e impede um tenant de "tomar" o domínio de outro.
4. **Domínio raiz:** orientar o `www` + redirecionamento do raiz (feito no registro.br ou no DNS do cliente). Suporte ao raiz por *CNAME flattening* quando o DNS do cliente tiver o recurso.
5. **Origem:** a Cloudflare encaminha para o balanceador da hospedagem (ADR-003). Origem protegida com certificado de origem da Cloudflare e acesso só pelos IPs dela (ou túnel).

**Plano B** (se a Cloudflare ficar inviável por custo ou política): Caddy on-demand TLS com `ask` apontando para o mesmo `storefront_domains` (só domínios verificados) e certificados num armazenamento compartilhado (Redis ou S3). A porta `ICustomDomainProvider` mantém essa troca local ao módulo.

### Antes de mudar o status para "Aceita"
- [ ] Domínio da marca registrado (F0-PR-01) e zona criada na Cloudflare.
- [ ] Prova de conceito: um domínio de teste com `www` em CNAME, validado por TXT, servindo a vitrine de staging com HTTPS.
- [ ] Confirmar o limite de criação de hostnames por API no plano escolhido.

## Consequências
- **Nova porta** `ICustomDomainProvider` (criar, consultar estado, remover) no módulo Storefront (ou Platform), com adaptador da Cloudflare e um simulado para desenvolvimento e testes. O token da API da Cloudflare fica em segredo, com permissão só para a zona.
- `storefront_domains` ganha estado (`Pending`, `Active`, `Failed`, `Removed`) e a data da última verificação. A loja só resolve domínios `Active`. Isso entra na suíte de isolamento entre tenants.
- O IP real do visitante vem no cabeçalho `CF-Connecting-IP`. A API e o Next.js precisam confiar nele (cabeçalhos encaminhados) para o rate limit e a auditoria.
- Cache da Cloudflare: páginas HTML da loja sem cache de borda no início (preço e estoque mudam); imagens e estáticos com cache longo.
- Custo variável: US$ 0,10 por domínio próprio por mês acima de 100. Isso entra no preço do plano que inclui domínio próprio.
- Revisar quando passar de 10.000 domínios próprios (negociação Enterprise) ou se clientes exigirem o domínio raiz sem `www` em escala.

## Fontes (consultadas em 14/12/2026)
- Cloudflare for SaaS — planos: https://developers.cloudflare.com/cloudflare-for-platforms/cloudflare-for-saas/plans/
- Cloudflare for SaaS — cotas e cobrança: https://developers.cloudflare.com/cloudflare-for-platforms/cloudflare-for-saas/quotas-and-billing/
- Cloudflare — tarefas comuns do SSL for SaaS: https://developers.cloudflare.com/ssl/ssl-for-saas/common-tasks/
