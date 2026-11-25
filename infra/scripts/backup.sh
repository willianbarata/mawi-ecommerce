#!/usr/bin/env bash
# Backup lógico do PostgreSQL local (ensaio da rotina de produção — docs/60 §7).
# Uso: infra/scripts/backup.sh [diretorio_destino]
set -euo pipefail
DEST="${1:-./backups}"
mkdir -p "$DEST"
FILE="$DEST/orbe-$(date +%Y%m%d-%H%M%S).dump"
docker exec orbe-postgres-1 pg_dump -U orbe_admin -d orbe -Fc > "$FILE"
echo "Backup gerado: $FILE ($(du -h "$FILE" | cut -f1))"
