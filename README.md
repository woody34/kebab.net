# Kebab

Kebab is a living knowledge base. Playwright specs and the recording toolchain capture walkthrough artifacts; post-processing turns them into articles. When the product changes, update the specs and regenerate.

## Features

- Capture how-tos from the real UI (screenshots, video, captions)
- Reader: search, bookmarks, walkthrough player, helpfulness
- Review queue, feedback triage, and Root branding control
- Persistence and auth as NATS sidecars: in-memory (default), Microsoft, or open stack

## Prerequisites

- **.NET 10 SDK**
- **Proto** (universal package manager)
- **Moon**
- **Docker Compose v2** (`docker compose`) for demo sidecar stacks
- **Node 20+** (Node **22 LTS** for `kebab:docs-capture` / Kokoro — Node 25 can crash native ONNX)
- **ffmpeg and ffprobe** on PATH for `kebab:docs-capture` polish
  - macOS: `brew install ffmpeg`
  - Debian/Ubuntu: `sudo apt install ffmpeg`
  - Windows: `winget install Gyan.FFmpeg` (or Chocolatey / Scoop)
- **Chromium** for Playwright (the capture task runs `playwright install chromium`)

`kebab:docs-capture` also needs npm install scripts enabled so `onnxruntime-node` can build.

## Run

```bash
moon run kebab:deps-start      # in-memory NATS sidecars (default)
# moon run kebab:deps-start-ms # SQL Server + Azurite + Entra
# moon run kebab:deps-start-os # MongoDB + GCS + Better Auth
# moon run kebab:deps-stop     # stop all three stacks

moon run kebab:dev
moon run kebab:docs-capture    # polished Getting Started articles (needs ffmpeg)
```

`deps-start*` downs the other compose projects (they share NATS :4222), starts the stack, and copies the matching `.env.compose*` onto `.env`. `docs-capture` reads that `.env` for ingest/publish tokens. Open **http://127.0.0.1:4200** and sign in — Getting Started how-tos include polished video and captions. Memory sidecars reset when the container restarts; capture again after that.

JSON-only fixtures (no media): `moon run kebab:seed`.

Without Docker: `cp .env.example .env` (`KEBAB_BUS=loopback`) then `moon run kebab:dev`.

| email | password | role |
|---|---|---|
| rhea@kebab.local | reader | Reader |
| rae@kebab.local | reviewer | Reviewer |
| ada@kebab.local | admin | Admin |
| root@kebab.local | root | Root |

Root opens `/control`. Login issues an HttpOnly `kebab.sid` cookie.

## Configuration

Every setting is an environment variable. `deps-start*` writes `.env`; otherwise copy `.env.example`. JSON values (`KEBAB_DEV_TOKENS`, `KEBAB_JWT_ROLE_MAP`, `KEBAB_TENANT_THEME`) must be single-quoted. An exported variable always wins over `.env`.

`KEBAB_BUS=loopback` binds in-process memory consumers (no broker). Compose uses `KEBAB_BUS=nats` (`nats://127.0.0.1:4222`). The API only produces on `kebab.data.*`, `kebab.objects.*`, `kebab.auth.*`, and `kebab.events.*`; sidecars consume. Leftover `KEBAB_*_PLUGIN` / `KEBAB_REPOSITORY` / `KEBAB_AUTH` ids fail at startup.

## Tasks

```bash
moon run kebab:build
moon run kebab:test
moon run kebab:format
moon run kebab:analyze
moon run kebab:lint
moon run kebab:web-test
moon run kebab:web-format
moon run kebab:web-build
moon run kebab:plugin-test
moon run kebab:run            # API only
moon run kebab:dev-api        # API on :3000
moon run kebab:dev-ui         # Angular on :4200
moon run kebab:dev            # API + UI
moon run kebab:seed
moon run kebab:deps-start
moon run kebab:deps-start-ms
moon run kebab:deps-start-os
moon run kebab:deps-stop
moon run kebab:docs-e2e
moon run kebab:docs-capture
moon run kebab:build-prod-ms   # systemd image: NATS + SQL/Azure/Entra sidecars + API
moon run kebab:build-prod-os   # systemd image: NATS + Mongo/GCS/Better Auth sidecars + API
```

`build-prod-ms` and `build-prod-os` publish the Angular SPA into the API, then pack NATS, the three sidecars, and the API into one image. systemd starts NATS, waits until each sidecar answers on the bus, then starts the API. A watchdog process exits (and takes the container with it) if any unit dies or `/api/health` fails. The container needs host cgroups and `SYS_ADMIN`, not `--privileged` — privileged systemd flushes host netfilter and takes down Docker networking.

```bash
# After the image builds, backends stay in compose; kebab is the systemd container.
docker compose -f deploy/docker-compose.prod-ms.yml up
docker compose -f deploy/docker-compose.prod-os.yml up
# Compare image size, RSS, and time to /api/health:
./deploy/benchmark.sh
```

## Layout

```
src/        domain, contract, application, bus, API
plugins/    NATS sidecars (memory, sqlserver, azure, mongodb-ts, gcs-ts, entra-auth, better-auth, …)
web/        Angular reader, review, and account surfaces
e2e/        Playwright living-docs captures
tests/      domain, contract, application, and HTTP suites
deploy/     systemd production images (Microsoft and open stack)
```
