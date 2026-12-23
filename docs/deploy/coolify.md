# Deploy no Coolify — MAWI Gestão (KVM4)

Checklist montado com o que deu errado nas publicações de 17/12/2026 no EasyPanel. **Ainda não testado num Coolify real.**

## 1. Antes de abrir o Coolify
- [ ] `git push` feito. No EasyPanel, o primeiro build falhou porque o GitHub estava com o commit antigo.
- [ ] DNS: um registro **A** para o IP da KVM4 em cada nome:

| Nome | Serviço do compose | Porta interna |
|---|---|---|
| `app.` | `backoffice` | 3000 |
| `console.` | `console` | 3000 |
| `pdv.` | `pos` | 3000 |
| `api.` | `api` | 8080 |
| `arquivos.` | `storage` | 9000 |
| `logs.` (opcional) | `seq` | 80 |
| endereço da loja | `storefront` | 3000 |

- [ ] Portas 80 e 443 abertas no firewall da Hostinger.
- [ ] Segredos **novos**, sem reaproveitar os do EasyPanel (parte deles apareceu em logs colados em chat). Modelo: `infra/prod.env.example`. Senhas só com letras e números: elas entram em connection strings.
- [ ] `DATA_ENCRYPTION_KEY` guardada num gerenciador de senhas. Depois que houver dados, não pode ser trocada nem perdida.

## 2. Criar o recurso
- [ ] Aplicação a partir do GitHub, repositório `mawi-ecommerce`, branch `main`, Build strategy **Compose**.
- [ ] **Base Directory:** `/infra`
- [ ] **Docker Compose Location:** `/docker-compose.prod.yml`

O compose usa `context: ..`, que o Coolify resolve a partir da Base Directory. Com `/`, o caminho sairia do repositório e o deploy pararia.

## 3. Variáveis (antes do primeiro deploy)
- [ ] Preencher **todas** antes de implantar. O Postgres grava as senhas só na primeira subida, com o volume vazio. Trocar a variável depois não muda a senha no banco e a API cai com `28P01: password authentication failed`.
- [ ] `STORAGE_PUBLIC_URL=https://arquivos.<domínio>`: endereço público. As fotos usam links assinados que o navegador do cliente abre.
- [ ] `PLATFORM_DOMAIN=<domínio da plataforma>`: entra no build. Mudou, precisa de novo deploy, não só restart.
- [ ] `MERCADOPAGO_*` (opcionais): aplicação da plataforma no Mercado Pago. Vazias, o Pix não aparece nas lojas. `MERCADOPAGO_REDIRECT_URI=https://<painel>/configuracoes/pagamentos/mercado-pago`, idêntica à cadastrada lá. Webhook do assunto "Orders": `https://<api>/api/v1/payments/webhooks/mercadopago`.
- [ ] Deixar as variáveis com a disponibilidade padrão (build e runtime): o compose usa `${VAR:?}` e pode parar o build se faltar alguma. Em **Advanced**, desligar a injeção automática de build args: os Dockerfiles já declaram os que usam.
- [ ] Manter **Environment values in logs** em `Hide all values`.

## 4. Domínios e deploy
- [ ] Em **Domains**, um domínio `https` por serviço, com a porta da tabela acima.
- [ ] Deploy.

## 5. Conferir, nesta ordem
- [ ] `postgres`: `CREATE ROLE` e `database system is ready to accept connections`
- [ ] `storage`: o domínio abre um XML com `AccessDenied` (esperado)
- [ ] `api`: `Aplicando migrações...` e `https://api.<domínio>/health/live` responde `Healthy`
- [ ] `worker`: o build publica `Mawi.Worker.csproj`, não `Mawi.Api`
- [ ] `backoffice`: criar a conta da empresa e entrar
- [ ] `pos`: entrar com a mesma conta
- [ ] `storefront`: abrir a loja, com as fotos aparecendo

## 6. Se der erro
| Sintoma | Causa | O que fazer |
|---|---|---|
| `28P01` na API | senha do banco diferente da primeira subida | `ALTER ROLE` no terminal do Postgres, ou apagar o volume se o banco estiver vazio |
| `... : not found` num `COPY`, ou contexto fora do repositório | Base Directory errada | `/infra` |
| `NETSDK1152` no worker, `CONSOLE_COOKIE` no console | corrigidos em `b4a2156` e `02d83ca` | conferir se o deploy pegou o commit novo |
| Avisos de `DataProtection` | o login é por JWT e não usa essas chaves | ignorar |

Ao mandar um log, copie só o trecho do erro.

## 7. Domínio próprio de cada cliente
1. O cliente cria um registro **A** do domínio dele para o IP da KVM4.
2. Ele informa o domínio no painel, em Loja virtual → Dados e domínio.
3. **Manual, por enquanto:** adicionar o domínio ao serviço `storefront` no Coolify e refazer o deploy, para sair o HTTPS.

Falta automatizar o passo 3 e validar que o cliente é dono do domínio (ADR-004). Até lá, só cadastre domínios de quem você conhece.

## 8. Antes de vender de verdade
- [ ] Backup diário do Postgres **fora** da KVM4, com uma restauração testada. `infra/scripts/backup.sh` aponta para o contêiner local e precisa ser adaptado.
- [ ] Pix real: hoje o checkout gera um Pix **simulado** (ADR-001).
- [ ] Envio real de e-mail e WhatsApp: hoje os dois são simulados e o código de login do cliente não chega.
