# syntax=docker/dockerfile:1.7
# Microsoft production image: systemd + NATS + SQL/Azure/Entra sidecars + API.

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
COPY apps/api/ apps/api/
COPY apps/sidecar-sqlserver/ apps/sidecar-sqlserver/
COPY apps/sidecar-azure/ apps/sidecar-azure/
COPY apps/sidecar-entra-auth/ apps/sidecar-entra-auth/
COPY --from=web /web/dist/kebab-web/browser/ apps/api/wwwroot/
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish apps/api/Kebab.Api.csproj -c Release -o /out/api --nologo \
 && dotnet publish apps/sidecar-sqlserver/Kebab.Sidecar.Sql.csproj -c Release -o /out/sql --nologo \
 && dotnet publish apps/sidecar-azure/Kebab.Sidecar.AzureBlobs.csproj -c Release -o /out/azure --nologo \
 && dotnet publish apps/sidecar-entra-auth/Kebab.Sidecar.EntraAuth.csproj -c Release -o /out/entra --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG TARGETARCH
ENV container=docker \
    DEBIAN_FRONTEND=noninteractive \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    SYSTEMD_LOG_TARGET=console \
    TARGETARCH=${TARGETARCH}

COPY infra/common/scripts/setup-runtime.sh infra/common/scripts/install-nats.sh /tmp/
RUN chmod +x /tmp/setup-runtime.sh /tmp/install-nats.sh \
 && /tmp/setup-runtime.sh \
 && /tmp/install-nats.sh \
 && rm /tmp/setup-runtime.sh /tmp/install-nats.sh

COPY nats.conf /etc/kebab/nats.conf
COPY infra/ms/env /etc/kebab/env
COPY infra/common/scripts/wait-http.sh infra/common/scripts/wait-bus.sh infra/common/scripts/watchdog.sh /usr/local/lib/kebab/
COPY infra/ms/systemd/*.service infra/ms/systemd/kebab.target /etc/systemd/system/
COPY infra/ms/systemd/health-plan.sh /etc/kebab/health-plan.sh
COPY --from=build /out/api /opt/kebab/api
COPY --from=build /out/sql /opt/kebab/sidecars/sql
COPY --from=build /out/azure /opt/kebab/sidecars/azure
COPY --from=build /out/entra /opt/kebab/sidecars/entra

RUN chmod 755 /usr/local/lib/kebab/*.sh \
 && chown -R kebab:kebab /opt/kebab /etc/kebab \
 && systemctl enable kebab.target kebab-nats.service kebab-data.service kebab-objects.service kebab-auth.service kebab-api.service kebab-watchdog.service

EXPOSE 3000
STOPSIGNAL SIGRTMIN+3
CMD ["/usr/lib/systemd/systemd", "--log-target=console", "--log-level=info"]
