#!/usr/bin/env bash
# Backup lógico do PostgreSQL local (ensaio da rotina de produção — docs/60 §7).
# Uso: infra/scripts/backup.sh [diretorio_destino]
set -euo pipefail
DEST="${1:-./backups}"
mkdir -p "$DEST"
FILE="$DEST/mawi-$(date +%Y%m%d-%H%M%S).dump"
docker exec mawi-postgres-1 pg_dump -U mawi_admin -d mawi -Fc > "$FILE"
echo "Backup gerado: $FILE ($(du -h "$FILE" | cut -f1))"
