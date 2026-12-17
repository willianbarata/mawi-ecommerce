# ADR-003 — Hospedagem e banco gerenciado

Status: Proposta (aguarda estimativa de custo na calculadora e créditos de startup — F0-PR-04)
Data: 2026-12-14

## Contexto
Hoje tudo roda em `infra/docker-compose.yml`: PostgreSQL 17, Redis 7, SeaweedFS (arquivos compatíveis com S3), Mailpit e Seq. Fora do compose rodam dois processos .NET (`Mawi.Api` e `Mawi.Worker`, este com as rotinas por tenant) e quatro apps Next.js (`backoffice`, `console`, `pos`, `storefront`).

Sem um lugar para rodar isso ficam travados: staging com deploy automático (F0-OP-06), produção com backups PITR, alertas e teste de restauração (F5-OP-01), os pilotos (M1) e a meta de 99,5% de disponibilidade (M5).

Requisitos:
- **Dados no Brasil** (LGPD; latência baixa para o PDV, o KDS e o garçom, que ainda fazem consulta periódica até o SignalR chegar);
- **PostgreSQL 17 gerenciado**, com PITR, réplica e as extensões que usamos (`pg_trgm`). A RLS é a base do isolamento (ADR-000b);
- **Sem superusuário** no gerenciado: a opção `LEAKPROOF` do ADR-009 deixa de valer, e a busca usa a função `SECURITY DEFINER` quando passar de ~100 mil itens;
- Redis gerenciado, armazenamento S3, e-mail transacional, contêineres para a API, o Worker e o Next.js;
- custo baixo no início (5 pilotos) e crescimento sem migração até 500 tenants (M5).

## Opções consideradas
Não há tabela pública comparável para PostgreSQL gerenciado na região de São Paulo. **Os custos saem das calculadoras oficiais** (anexar o resultado a este ADR antes de aceitá-lo).

| Opção | Prós | Contras | Custo |
|---|---|---|---|
| **AWS sa-east-1** — ECS Fargate (ou App Runner), RDS PostgreSQL, ElastiCache, S3, SES | Região em São Paulo há mais de 10 anos. RDS com PITR de até 35 dias, Multi-AZ e réplica de leitura. S3 nativo (o SeaweedFS já fala o protocolo). Mais documentação e mais gente que conhece | sa-east-1 é uma das regiões mais caras da AWS. Muitas peças para configurar (VPC, IAM). Saída de dados cobrada | Calculadora AWS (sa-east-1) |
| **Azure Brazil South** — Container Apps, Azure Database for PostgreSQL Flexible Server, Azure Cache for Redis, Blob Storage | Afinidade com .NET. Container Apps é mais simples que o ECS. Flexible Server tem PITR e alta disponibilidade. **Programa de créditos para startups** costuma ser generoso | Blob não é S3: precisa de adaptador ou gateway compatível. Histórico de cobrança e quotas mais confuso na região Brasil | Calculadora Azure (Brazil South) |
| **Google Cloud southamerica-east1** — Cloud Run, Cloud SQL, Memorystore, GCS | Cloud Run escala a zero (barato em staging). Cloud SQL tem PITR | GCS fala S3 só pela API de interoperabilidade. Time sem experiência | Calculadora GCP |
| **Nuvem nacional (Magalu Cloud)** | Faturamento em reais e dados em empresa brasileira | Catálogo gerenciado mais novo: confirmar PostgreSQL 17, PITR e SLA. Menos material e menos integrações (CI, observabilidade) | Tabela do fornecedor |
| **VPS + PostgreSQL próprio** (Hetzner, DigitalOcean, OVH) | Muito barato. Superusuário disponível | Sem região no Brasil nos mais baratos (latência de ~120 ms ou mais para o PDV). **Backup, PITR, failover e atualização por nossa conta**: risco alto para um time pequeno com dados fiscais | Baixo, mas o custo real é a operação |

## Decisão (proposta)
**AWS sa-east-1, com o mínimo de peças gerenciadas:**

| Peça | Serviço | Observação |
|---|---|---|
| API, Worker e os 4 apps Next.js | ECS Fargate (1 cluster, um serviço por app) atrás de um ALB | Imagens no ECR, deploy pelo GitHub Actions (F0-OP-06) |
| Banco | RDS PostgreSQL 17, Multi-AZ em produção, PITR de 14 dias | Staging em instância única pequena |
| Cache e SignalR backplane | ElastiCache (Redis/Valkey) | |
| Arquivos | S3 (um bucket por ambiente, prefixo por tenant) | Troca direta do SeaweedFS, mesma API |
| E-mail | SES | Mailpit continua no desenvolvimento |
| Logs e traces | Seq em contêiner no início; OpenTelemetry → CloudWatch ou Grafana Cloud depois (F0-OP-08) | |
| Borda, DNS e SSL | Cloudflare (ADR-004) | O tráfego da loja passa pela Cloudflare antes do ALB |

Por que AWS: é a opção em que **PITR, Multi-AZ e S3** (as três coisas que não podemos errar com dados fiscais) são nativas na região de São Paulo e conhecidas pelo mercado. Também não exige adaptador novo para os arquivos.

**Condição que inverte a decisão:** se os créditos para startup da Azure (ou do Google) cobrirem 12 meses ou mais de operação e os da AWS não, adotar a **Azure Brazil South**, com Container Apps + Flexible Server e um adaptador de Blob atrás da porta de arquivos.

### Antes de mudar o status para "Aceita"
- [ ] Estimativa nas calculadoras para dois cenários: pilotos (5 tenants) e M5 (500 tenants, 50 pedidos/s de pico — F12-QA-02).
- [ ] Pedir os créditos de startup (AWS Activate, Microsoft for Startups, Google for Startups) e comparar.
- [ ] Confirmar no RDS: PostgreSQL 17, `pg_trgm`, e que o papel `mawi_app` sem `BYPASSRLS` funciona com o usuário mestre do RDS (as migrações rodam com o papel dono).
- [ ] Rodar o `CatalogSearchPerformanceTests` contra uma instância de staging, para conferir a meta do ADR-009 sem `LEAKPROOF`.

## Consequências
- Infraestrutura como código (Terraform ou OpenTofu, licença permissiva) em `infra/terraform`. O compose continua para o desenvolvimento local.
- Pipeline: build das imagens → testes → deploy em staging a cada merge na `main` → produção por tag. **Pré-requisito: o repositório ainda não tem remote**; criar o repositório no GitHub vem antes de tudo.
- ADR-009: a opção `LEAKPROOF` sai da lista; fica a função `SECURITY DEFINER`, ou Meilisearch/Typesense em contêiner.
- Teste de restauração do PITR por mês, como rotina (F5-OP-01).
- Revisar na F12-BE-07 (performance e limites por plano) ou se o custo mensal por tenant ativo passar de 15% do ticket médio do plano.

## Fontes (consultadas em 14/12/2026)
- AWS — preços do RDS para PostgreSQL: https://aws.amazon.com/pt/rds/postgresql/pricing/
- Azure — preços do PostgreSQL Flexible Server: https://azure.microsoft.com/pt-br/pricing/details/postgresql/flexible-server/
- Google Cloud — preços do Cloud SQL: https://cloud.google.com/sql/pricing?hl=pt-br
