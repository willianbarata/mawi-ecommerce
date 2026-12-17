# Imagem de um app Next.js do monorepo. Contexto de build: a raiz do repositório.
#   docker build -f frontend/Dockerfile --build-arg APP=backoffice .
# APP: backoffice | console | pos | storefront
# Variáveis NEXT_PUBLIC_* e as rewrites do next.config entram no build: troque-as e refaça o build.
# Passo a passo no EasyPanel: docs/deploy/easypanel.md

FROM node:22-alpine AS base
RUN corepack enable && corepack prepare pnpm@10.10.0 --activate
ENV NEXT_TELEMETRY_DISABLED=1

FROM base AS build
ARG APP
ARG MAWI_API_URL=http://api:8080
ARG NEXT_PUBLIC_PLATFORM_DOMAIN=
ENV MAWI_API_URL=${MAWI_API_URL} \
    NEXT_PUBLIC_PLATFORM_DOMAIN=${NEXT_PUBLIC_PLATFORM_DOMAIN}
WORKDIR /repo
COPY frontend/ .
RUN test -n "$APP" || (echo "Informe --build-arg APP=<backoffice|console|pos|storefront>" && exit 1)
RUN pnpm install --frozen-lockfile --filter mawi-frontend --filter "@mawi/${APP}..."
RUN pnpm --filter "@mawi/${APP}" build && mkdir -p "apps/${APP}/public"

FROM node:22-alpine AS runtime
ARG APP
ENV APP=${APP} \
    NODE_ENV=production \
    NEXT_TELEMETRY_DISABLED=1 \
    PORT=3000 \
    HOSTNAME=0.0.0.0
WORKDIR /app
COPY --from=build --chown=node:node /repo/apps/${APP}/.next/standalone ./
COPY --from=build --chown=node:node /repo/apps/${APP}/.next/static ./apps/${APP}/.next/static
COPY --from=build --chown=node:node /repo/apps/${APP}/public ./apps/${APP}/public
USER node
EXPOSE 3000
CMD ["sh", "-c", "exec node apps/$APP/server.js"]
