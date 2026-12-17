# PostgreSQL 17 com os papéis e extensões da plataforma. Contexto de build: a raiz do repositório.
# Variáveis: POSTGRES_USER, POSTGRES_PASSWORD, POSTGRES_DB, MAWI_APP_PASSWORD, MAWI_MIGRATOR_PASSWORD.
FROM postgres:17-alpine
COPY infra/postgres/prod/01-roles.sh /docker-entrypoint-initdb.d/01-roles.sh
RUN chmod +x /docker-entrypoint-initdb.d/01-roles.sh
