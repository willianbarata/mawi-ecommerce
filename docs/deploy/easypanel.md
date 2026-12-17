# Deploy no EasyPanel — MAWI Gestão

Cada sistema roda em um contêiner próprio. No EasyPanel, cada linha da tabela abaixo é um serviço do tipo **App** dentro de um mesmo projeto (sugestão de nome: `mawi`).

> Alternativa: um serviço do tipo **Compose** apontando para `infra/docker-compose.prod.yml`. Sobe tudo de uma vez, com as mesmas imagens. Os nomes internos passam a ser os nomes do compose (`postgres`, `api`...), que já estão no arquivo.

## Serviços

**Em todos os serviços que vêm do GitHub:** caminho de build `/` (a raiz) e, no campo do arquivo, o caminho completo do Dockerfile, como na coluna abaixo.

| Serviço | Origem | Arquivo do Dockerfile | Porta | Domínio | Volume |
|---|---|---|---|---|---|
| `postgres` | GitHub | `infra/postgres/Dockerfile` | 5432 | — (interno) | `/var/lib/postgresql/data` |
| `storage` | GitHub | `infra/storage/Dockerfile` | 9000 | opcional (`arquivos.seudominio`) | `/data` |
| `seq` | imagem `datalust/seq:latest` | — | 80 | opcional (`logs.seudominio`) | `/data` |
| `api` | GitHub | `backend/Dockerfile` | 8080 | `api.seudominio` | — |
| `worker` | GitHub | `backend/Dockerfile` | 8080 | — (interno) | — |
| `backoffice` | GitHub | `frontend/Dockerfile` | 3000 | `app.seudominio` | — |
| `console` | GitHub | `frontend/Dockerfile` | 3000 | `console.seudominio` | — |
| `pos` | GitHub | `frontend/Dockerfile` | 3000 | `pdv.seudominio` | — |
| `storefront` | GitHub | `frontend/Dockerfile` | 3000 | domínio das lojas (`*.seudominio` e domínios próprios) | — |

**Nome interno:** no EasyPanel um serviço fala com outro por `<projeto>_<serviço>`. Com o projeto `mawi`, o banco é `mawi_postgres`, a API é `mawi_api` e assim por diante. É esse nome que vai nas variáveis abaixo.

**Ordem para subir:** `postgres` → `storage` → `seq` → `api` → `worker` → apps Next.

## Variáveis de ambiente

Gere os segredos com `openssl rand -hex 32` e a chave de dados com `openssl rand -base64 32`. Use senhas **só com letras e números** (elas entram em connection strings). O modelo completo está em `infra/prod.env.example`.

### postgres
```
POSTGRES_USER=mawi_admin
POSTGRES_PASSWORD=<senha>
POSTGRES_DB=mawi
MAWI_APP_PASSWORD=<senha>
MAWI_MIGRATOR_PASSWORD=<senha>
```
Os papéis `mawi_app` e `mawi_migrator` e as extensões são criados **só na primeira subida** (volume vazio).

### storage
```
S3_ACCESS_KEY=<chave>
S3_SECRET_KEY=<segredo>
```

### seq
```
ACCEPT_EULA=Y
SEQ_FIRSTRUN_ADMINPASSWORD=<senha>
```

### api
```
RUN_MIGRATIONS=true
Outbox__Enabled=false
Database__ConnectionString=Host=mawi_postgres;Port=5432;Database=mawi;Username=mawi_app;Password=<MAWI_APP_PASSWORD>
Database__MigrationsConnectionString=Host=mawi_postgres;Port=5432;Database=mawi;Username=mawi_admin;Password=<POSTGRES_PASSWORD>
Jwt__SigningKey=<segredo>
Security__DataEncryptionKey=<chave base64>
Storage__ServiceUrl=http://mawi_storage:9000
Storage__AccessKey=<S3_ACCESS_KEY>
Storage__SecretKey=<S3_SECRET_KEY>
Storage__Bucket=mawi
Serilog__WriteTo__0__Args__serverUrl=http://mawi_seq:5341
```
`RUN_MIGRATIONS=true` aplica as migrações a cada deploy, antes de a API subir.

### worker
As mesmas variáveis da `api`, **sem** `RUN_MIGRATIONS` e **sem** `Outbox__Enabled`, mais:
```
HOST_PROJECT=Mawi.Worker
```

### backoffice, console, pos, storefront
```
APP=backoffice            # console | pos | storefront
MAWI_API_URL=http://mawi_api:8080
NEXT_PUBLIC_PLATFORM_DOMAIN=seudominio
```
`APP`, `HOST_PROJECT` e as `NEXT_PUBLIC_*` são usadas **no build** (o EasyPanel repassa as variáveis do serviço como build args). No `storefront` a `MAWI_API_URL` também entra no build, por causa do proxy `/api/v1`. Mudou alguma delas: faça um novo deploy.

## Cuidados
- **Não troque `Security__DataEncryptionKey` depois de ter dados**: ela cifra campos no banco.
- **Backup**: ative o backup do volume do `postgres` no EasyPanel ou agende `pg_dump` (ver `infra/scripts/backup.sh`).
- A ADR-003 (hospedagem) ainda propõe AWS. Se o EasyPanel for a escolha, atualize a ADR.
- Desenvolvimento local continua em `infra/docker-compose.yml`.

## Testar o compose de produção na máquina
```
cp infra/prod.env.example infra/.env    # preencha
docker compose -f infra/docker-compose.prod.yml --env-file infra/.env up -d --build
```
