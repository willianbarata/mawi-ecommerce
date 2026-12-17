-- Papéis de banco da plataforma (ver docs/10-arquitetura.md §6.3 e F0-BE-06).
-- mawi_migrator: dono dos schemas/tabelas, executa migrações.
-- mawi_app: usuário da aplicação. NÃO é dono das tabelas e NÃO tem BYPASSRLS,
--           portanto a Row-Level Security sempre se aplica a ele.

CREATE ROLE mawi_migrator LOGIN PASSWORD 'mawi_migrator_dev' NOSUPERUSER CREATEDB NOBYPASSRLS;
CREATE ROLE mawi_app      LOGIN PASSWORD 'mawi_app_dev'      NOSUPERUSER NOBYPASSRLS;

GRANT ALL PRIVILEGES ON DATABASE mawi TO mawi_migrator;
GRANT CONNECT ON DATABASE mawi TO mawi_app;

\connect mawi
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS btree_gist;
GRANT CREATE ON DATABASE mawi TO mawi_migrator;
