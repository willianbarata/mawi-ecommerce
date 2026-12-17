#!/bin/sh
# RUN_MIGRATIONS=true: aplica as migrações (usuário dono dos schemas) antes de subir.
# Ligue só na API; o Worker sobe depois, sem migrar.
set -e

if [ "$RUN_MIGRATIONS" = "true" ]; then
  echo "Aplicando migrações..."
  dotnet "$HOST_DLL" migrate
fi

exec dotnet "$HOST_DLL" "$@"
