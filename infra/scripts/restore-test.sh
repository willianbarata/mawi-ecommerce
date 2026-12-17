#!/usr/bin/env bash
# Teste de restauração (rotina mensal — "backup não testado não existe").
# Restaura o dump num banco temporário e compara a contagem de linhas por tabela.
# Uso: infra/scripts/restore-test.sh caminho/do/arquivo.dump
set -euo pipefail
FILE="$1"
TMP_DB="mawi_restore_test_$(date +%s)"
COUNT_SQL="select schemaname||'.'||relname||'='||n_live_tup from pg_stat_user_tables order by 1"

docker exec mawi-postgres-1 psql -U mawi_admin -d postgres -qc "CREATE DATABASE $TMP_DB"
docker exec -i mawi-postgres-1 pg_restore -U mawi_admin -d "$TMP_DB" --no-owner < "$FILE"
docker exec mawi-postgres-1 psql -U mawi_admin -d "$TMP_DB" -qc "ANALYZE"
docker exec mawi-postgres-1 psql -U mawi_admin -d mawi -qc "ANALYZE"
diff <(docker exec mawi-postgres-1 psql -U mawi_admin -d mawi -tAc "$COUNT_SQL") \
     <(docker exec mawi-postgres-1 psql -U mawi_admin -d "$TMP_DB" -tAc "$COUNT_SQL") \
  && echo "Restauração OK: contagens idênticas." || echo "ATENÇÃO: contagens diferentes (o banco pode ter mudado desde o backup)."
docker exec mawi-postgres-1 psql -U mawi_admin -d postgres -qc "DROP DATABASE $TMP_DB"
