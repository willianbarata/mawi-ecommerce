-- Papéis de banco da plataforma (ver docs/10-arquitetura.md §6.3 e F0-BE-06).
-- orbe_migrator: dono dos schemas/tabelas, executa migrações.
-- orbe_app: usuário da aplicação. NÃO é dono das tabelas e NÃO tem BYPASSRLS,
--           portanto a Row-Level Security sempre se aplica a ele.

CREATE ROLE orbe_migrator LOGIN PASSWORD 'orbe_migrator_dev' NOSUPERUSER CREATEDB NOBYPASSRLS;
CREATE ROLE orbe_app      LOGIN PASSWORD 'orbe_app_dev'      NOSUPERUSER NOBYPASSRLS;

GRANT ALL PRIVILEGES ON DATABASE orbe TO orbe_migrator;
GRANT CONNECT ON DATABASE orbe TO orbe_app;

\connect orbe
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS btree_gist;
GRANT CREATE ON DATABASE orbe TO orbe_migrator;
