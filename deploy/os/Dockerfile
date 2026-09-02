# syntax=docker/dockerfile:1.7
# Open-stack production image: systemd + NATS + Mongo/GCS/Better Auth sidecars + API.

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

WORKDIR /opt/kebab/sidecars/better-auth
COPY plugins/better-auth/server/package.json ./
RUN --mount=type=cache,target=/root/.npm npm install --omit=dev
COPY plugins/better-auth/server/src ./src

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG TARGETARCH
ENV container=docker \
    DEBIAN_FRONTEND=noninteractive \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    SYSTEMD_LOG_TARGET=console \
    TARGETARCH=${TARGETARCH}

COPY deploy/common/scripts/setup-runtime.sh deploy/common/scripts/install-nats.sh /tmp/
COPY --from=node-sidecars /usr/local /usr/local
RUN chmod +x /tmp/setup-runtime.sh /tmp/install-nats.sh \
 && /tmp/setup-runtime.sh \
 && /tmp/install-nats.sh \
 && rm /tmp/setup-runtime.sh /tmp/install-nats.sh

COPY nats.conf /etc/kebab/nats.conf
COPY deploy/os/env /etc/kebab/env
COPY deploy/common/scripts/*.sh /usr/local/lib/kebab/
COPY deploy/common/systemd/kebab-nats.service deploy/common/systemd/kebab-api.service deploy/common/systemd/kebab-watchdog.service deploy/common/systemd/kebab.target /etc/systemd/system/
COPY deploy/os/systemd/ /etc/systemd/system/
COPY --from=build /out/api /opt/kebab/api
COPY --from=node-sidecars /opt/kebab/sidecars /opt/kebab/sidecars

RUN chmod 755 /usr/local/lib/kebab/*.sh \
 && mkdir -p /var/lib/kebab/better-auth \
 && chown -R kebab:kebab /opt/kebab /etc/kebab /var/lib/kebab \
 && systemctl enable kebab.target kebab-nats.service kebab-data.service kebab-objects.service kebab-auth.service kebab-api.service kebab-watchdog.service

EXPOSE 3000 3301
STOPSIGNAL SIGRTMIN+3
CMD ["/usr/lib/systemd/systemd", "--log-target=console", "--log-level=info"]
