# kebab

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
- **Docker** (demo sidecar stacks)
- **Node 20+** (Node **22 LTS** for `kebab:docs-capture` / Kokoro)

## Run

```bash
moon run kebab:start-deps      # in-memory NATS sidecars (default)
# moon run kebab:start-deps-ms # SQL Server + Azurite + Entra
# moon run kebab:start-deps-os # MongoDB + GCS + Better Auth
# moon run kebab:deps-stop     # stop all three stacks

moon run kebab:dev
moon run kebab:seed
```

`start-deps*` downs the other compose projects (they share NATS :4222), starts the stack, and copies the matching `.env.compose*` onto `.env`. `deps-stop` downs all of them. Open **http://127.0.0.1:4200** (API is :3000). Memory sidecars reset when the container restarts; seed again after that.

Without Docker: `cp .env.example .env` (`KEBAB_BUS=loopback`) then `moon run kebab:dev`.

| email | password | role |
|---|---|---|
| rhea@kebab.local | reader | Reader |
| rae@kebab.local | reviewer | Reviewer |
| ada@kebab.local | admin | Admin |
| root@kebab.local | root | Root |

Root opens `/control`. Login issues an HttpOnly `kebab.sid` cookie.

## Configuration

Every setting is an environment variable. `start-deps*` writes `.env`; otherwise copy `.env.example`. JSON values (`KEBAB_DEV_TOKENS`, `KEBAB_JWT_ROLE_MAP`, `KEBAB_TENANT_THEME`) must be single-quoted. An exported variable always wins over `.env`.

`KEBAB_BUS=loopback` binds in-process memory consumers (no broker). Compose uses `KEBAB_BUS=nats` (`nats://127.0.0.1:4222`). The API only produces on `kebab.data.*`, `kebab.objects.*`, `kebab.auth.*`, and `kebab.events.*`; sidecars consume. Leftover `KEBAB_*_PLUGIN` / `KEBAB_REPOSITORY` / `KEBAB_AUTH` ids fail at startup.

## Tasks

```bash
moon run kebab:build
moon run kebab:test
moon run kebab:format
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
moon run kebab:start-deps
moon run kebab:start-deps-ms
moon run kebab:start-deps-os
moon run kebab:deps-stop
moon run kebab:docs-e2e
moon run kebab:docs-capture
```

## Layout

```
src/        domain, contract, application, bus, API
plugins/    NATS sidecars (memory, sqlserver, azure, mongodb-ts, gcs-ts, entra-auth, better-auth, …)
web/        Angular reader, review, and account surfaces
e2e/        Playwright living-docs captures
tests/      domain, contract, application, and HTTP suites
```
