#!/usr/bin/env bash
# Teste de restauração (rotina mensal — "backup não testado não existe").
# Restaura o dump num banco temporário e compara a contagem de linhas por tabela.
# Uso: infra/scripts/restore-test.sh caminho/do/arquivo.dump
set -euo pipefail
FILE="$1"
TMP_DB="orbe_restore_test_$(date +%s)"
COUNT_SQL="select schemaname||'.'||relname||'='||n_live_tup from pg_stat_user_tables order by 1"

docker exec orbe-postgres-1 psql -U orbe_admin -d postgres -qc "CREATE DATABASE $TMP_DB"
docker exec -i orbe-postgres-1 pg_restore -U orbe_admin -d "$TMP_DB" --no-owner < "$FILE"
docker exec orbe-postgres-1 psql -U orbe_admin -d "$TMP_DB" -qc "ANALYZE"
docker exec orbe-postgres-1 psql -U orbe_admin -d orbe -qc "ANALYZE"
diff <(docker exec orbe-postgres-1 psql -U orbe_admin -d orbe -tAc "$COUNT_SQL") \
     <(docker exec orbe-postgres-1 psql -U orbe_admin -d "$TMP_DB" -tAc "$COUNT_SQL") \
  && echo "Restauração OK: contagens idênticas." || echo "ATENÇÃO: contagens diferentes (o banco pode ter mudado desde o backup)."
docker exec orbe-postgres-1 psql -U orbe_admin -d postgres -qc "DROP DATABASE $TMP_DB"
