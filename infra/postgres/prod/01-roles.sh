#!/bin/sh
# Papéis de banco em produção (mesmo desenho de infra/postgres/init/01-roles.sql, senhas por variável).
# mawi_migrator: pode criar objetos. mawi_app: usuário da aplicação, sem BYPASSRLS (a RLS sempre vale).
# Roda uma única vez, quando o volume de dados está vazio.
set -eu

: "${MAWI_APP_PASSWORD:?defina MAWI_APP_PASSWORD}"
: "${MAWI_MIGRATOR_PASSWORD:?defina MAWI_MIGRATOR_PASSWORD}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v app_pw="$MAWI_APP_PASSWORD" -v migrator_pw="$MAWI_MIGRATOR_PASSWORD" -v db="$POSTGRES_DB" <<'SQL'
CREATE ROLE mawi_migrator LOGIN PASSWORD :'migrator_pw' NOSUPERUSER CREATEDB NOBYPASSRLS;
CREATE ROLE mawi_app      LOGIN PASSWORD :'app_pw'      NOSUPERUSER NOBYPASSRLS;

GRANT ALL PRIVILEGES ON DATABASE :"db" TO mawi_migrator;
GRANT CONNECT ON DATABASE :"db" TO mawi_app;

CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS btree_gist;
SQL
