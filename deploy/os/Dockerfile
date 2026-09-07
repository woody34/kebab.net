# syntax=docker/dockerfile:1.7
# Open-stack production image: NATS + Mongo/GCS/Better Auth sidecars + API.
#
# Two final targets share every build stage:
#   --target systemd  (default) systemd PID 1. VM, GKE, Compute Engine, compose.
#   --target cloudrun           deploy/supervisor/init.mjs PID 1. Cloud Run.
# Both read deploy/services.json, so they agree on start order and health.

FROM node:22-bookworm-slim AS web
WORKDIR /web
COPY apps/web/package.json apps/web/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci
COPY apps/web/ ./
RUN mkdir -p public
ENV CI=true
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .editorconfig ./
COPY libs/ libs/
COPY src/ src/
COPY --from=web /web/dist/kebab-web/browser/ src/Kebab.Api/wwwroot/
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish src/Kebab.Api/Kebab.Api.csproj -c Release -o /out/api --nologo

FROM node:22-bookworm-slim AS node-sidecars
RUN apt-get update \
 && apt-get install -y --no-install-recommends python3 make g++ \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /opt/kebab/sidecars/mongo
COPY plugins/mongodb-ts/package.json plugins/mongodb-ts/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --omit=dev
COPY plugins/mongodb-ts/src ./src

WORKDIR /opt/kebab/sidecars/gcs
COPY plugins/gcs-ts/package.json plugins/gcs-ts/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --omit=dev
COPY plugins/gcs-ts/src ./src

# npm ci, not npm install: better-auth needs an exact zod, and a floating
# resolution drops it and breaks the sidecar at import time.
WORKDIR /opt/kebab/sidecars/better-auth
COPY plugins/better-auth/server/package.json plugins/better-auth/server/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --omit=dev
COPY plugins/better-auth/server/src ./src

# ---------------------------------------------------------------- common runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG TARGETARCH
ENV container=docker \
    DEBIAN_FRONTEND=noninteractive \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    KEBAB_STACK=os \
    TARGETARCH=${TARGETARCH}

COPY deploy/common/scripts/install-nats.sh /tmp/
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl ca-certificates unzip tar \
 && rm -rf /var/lib/apt/lists/* \
 && id kebab >/dev/null 2>&1 || useradd --system --home /opt/kebab --shell /usr/sbin/nologin kebab \
 && mkdir -p /opt/kebab /var/lib/kebab /etc/kebab /usr/local/lib/kebab \
 && chmod +x /tmp/install-nats.sh && /tmp/install-nats.sh && rm /tmp/install-nats.sh

# Only the node binary: it is self-contained, and each sidecar carries its own
# tsx and deps. npm is a build-time tool and has no business in the runtime.
COPY --from=node-sidecars /usr/local/bin/node /usr/local/bin/node
COPY nats.conf /etc/kebab/nats.conf
COPY deploy/os/env /etc/kebab/env
COPY deploy/common/scripts/wait-http.sh deploy/common/scripts/wait-bus.sh deploy/common/scripts/watchdog.sh /usr/local/lib/kebab/
COPY --from=build /out/api /opt/kebab/api
COPY --from=node-sidecars /opt/kebab/sidecars /opt/kebab/sidecars
RUN chmod 755 /usr/local/lib/kebab/*.sh && chown -R kebab:kebab /opt/kebab /etc/kebab /var/lib/kebab

# ------------------------------------------------------------- systemd target
FROM runtime AS systemd
ENV SYSTEMD_LOG_TARGET=console
COPY deploy/common/scripts/setup-runtime.sh /tmp/
RUN chmod +x /tmp/setup-runtime.sh && /tmp/setup-runtime.sh && rm /tmp/setup-runtime.sh

COPY deploy/os/systemd/*.service deploy/os/systemd/kebab.target /etc/systemd/system/
COPY deploy/os/systemd/health-plan.sh /etc/kebab/health-plan.sh
RUN systemctl enable kebab.target kebab-nats.service kebab-data.service \
      kebab-objects.service kebab-auth.service kebab-api.service kebab-watchdog.service

EXPOSE 3000 3301
STOPSIGNAL SIGRTMIN+3
CMD ["/usr/lib/systemd/systemd", "--log-target=console", "--log-level=info"]

# ------------------------------------------------------------ Cloud Run target
# No systemd here: Cloud Run grants neither SYS_ADMIN nor a writable cgroup
# mount, so systemd cannot be PID 1. The supervisor enforces the same contract.
FROM runtime AS cloudrun
COPY deploy/services.json deploy/manifest.mjs /opt/kebab/deploy/
COPY deploy/supervisor/init.mjs /opt/kebab/deploy/supervisor/
RUN chown -R kebab:kebab /opt/kebab/deploy

USER kebab
ENV PORT=8080 \
    KEBAB_ENV_FILE=/etc/kebab/env \
    KEBAB_LIB_DIR=/usr/local/lib/kebab
EXPOSE 8080
STOPSIGNAL SIGTERM
CMD ["/usr/local/bin/node", "/opt/kebab/deploy/supervisor/init.mjs"]
