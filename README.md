# Kebab

Kebab is a living knowledge base. Playwright specs and the recording toolchain capture walkthrough artifacts; post-processing turns them into articles. When the product changes, update the specs and regenerate.

This repository is a **polyglot monorepo**: proto pins tool versions, moon owns the project graph and tasks. It was extracted from [`woody34/iron`](https://github.com/woody34/iron) `apps/kebab`.

## Features

- Capture how-tos from the real UI (screenshots, video, captions)
- Reader: search, bookmarks, walkthrough player, helpfulness
- Review queue, feedback triage, and Root branding control
- Persistence and auth as NATS sidecars: in-memory (default), Microsoft, or open stack

## Prerequisites

- **[Proto](https://moonrepo.dev/docs/proto)** — installs Node, npm, and moon from `.prototools`
- **[.NET 10 SDK](https://dotnet.microsoft.com/download)** — pinned in `global.json` (Visual Studio and CI use this)
- **Docker Compose v2** (`docker compose`) for demo sidecar stacks
- **ffmpeg and ffprobe** on PATH for `moon run docs-capture` polish
  - macOS: `brew install ffmpeg`
  - Debian/Ubuntu: `sudo apt install ffmpeg`
  - Windows: `winget install Gyan.FFmpeg` (or Chocolatey / Scoop)
- **Chromium** for Playwright (the capture task runs `playwright install chromium`)

Node **22 LTS** is required for `docs-capture` / Kokoro — Node 25 can crash native ONNX. Proto pins that version. `docs-capture` also needs npm install scripts enabled so `onnxruntime-node` can build.

Polish must run with exactly one copy of `@huggingface/transformers` in `apps/e2e/node_modules`. Argo's Whisper transcriber and `kokoro-js` each depend on it, and each copy loads its own native `onnxruntime-node`; two ONNX Runtime dylibs in one process crash Kokoro with SIGSEGV/SIGABRT. The `overrides` entry in `apps/e2e/package.json` pins them to one version — check it with `npm --prefix apps/e2e ls @huggingface/transformers --all` if polish starts dying in native code.

## Setup

```sh
bash <(curl -fsSL https://moonrepo.dev/install/proto.sh)
source ~/.bashrc   # or ~/.zshrc
cd kebab.net
proto install
moon setup
```

`moon setup` installs per-project npm dependencies using the Node/npm versions proto installed.

## Run

```bash
moon run deps-start      # in-memory NATS sidecars (default)
# moon run deps-start-ms # SQL Server + Azurite + Entra
# moon run deps-start-os # MongoDB + GCS + Better Auth
# moon run deps-stop     # stop all three stacks

moon run dev
moon run docs-capture    # polished Getting Started articles (needs ffmpeg)
```

`deps-start*` downs the other compose projects (they share NATS :4222), starts the stack, and copies the matching `.env.compose*` onto `.env`. `docs-capture` reads that `.env` for ingest/publish tokens. Open **http://127.0.0.1:4200** and sign in — Getting Started how-tos include polished video and captions. Memory sidecars reset when the container restarts; capture again after that.

JSON-only fixtures (no media): `moon run seed`.

Without Docker: `cp .env.example .env` (`KEBAB_BUS=loopback`) then `moon run dev`.

| email            | password | role     |
| ---------------- | -------- | -------- |
| rhea@kebab.local | reader   | Reader   |
| rae@kebab.local  | reviewer | Reviewer |
| ada@kebab.local  | admin    | Admin    |
| root@kebab.local | root     | Root     |

Root opens `/control`. Login issues an HttpOnly `kebab.sid` cookie.

The API is the default moon project, so `moon run dev` is the same as `moon run api:dev`.

## Configuration

Every setting is an environment variable. `deps-start*` writes `.env`; otherwise copy `.env.example`. JSON values (`KEBAB_DEV_TOKENS`, `KEBAB_JWT_ROLE_MAP`, `KEBAB_TENANT_THEME`) must be single-quoted. An exported variable always wins over `.env`.

`KEBAB_BUS=loopback` binds in-process memory consumers (no broker). Compose uses `KEBAB_BUS=nats` (`nats://127.0.0.1:4222`). The API only produces on `kebab.data.*`, `kebab.objects.*`, `kebab.auth.*`, and `kebab.events.*`; sidecars consume. Leftover `KEBAB_*_PLUGIN` / `KEBAB_REPOSITORY` / `KEBAB_AUTH` ids fail at startup.

## Tasks

```bash
moon check --all          # every project's CI checks
moon ci                   # affected graph (used in GitHub Actions)

moon run build            # .NET solution
moon run test             # .NET tests
moon run format           # `dotnet format --verify-no-changes`
moon run analyze          # Roslyn analyzers + style
moon run web:lint
moon run web:test
moon run web:format
moon run web:build
moon run :test            # every project with a test task (API, web, e2e units, Node sidecars)
moon run plugin-test      # Node sidecars only
moon run run              # API only
moon run dev-api          # API on :3000
moon run dev-ui           # Angular on :4200 (waits for API health)
moon run web:dev          # Angular only
moon run dev              # API + UI
moon run seed
moon run deps-start
moon run deps-start-ms
moon run deps-start-os
moon run deps-stop
moon run docs-e2e
moon run docs-capture
moon run e2e:a11y         # WCAG 2.1 AA gate (axe-core + keyboard/focus checks)
moon run build-prod-ms    # systemd image: NATS + SQL/Azure/Entra sidecars + API
moon run build-prod-os    # systemd image: NATS + Mongo/GCS/Better Auth sidecars + API
```

`build-prod-ms` and `build-prod-os` publish the Angular SPA into the API, then pack NATS, the three sidecars, and the API into one image. systemd starts NATS, waits until each sidecar answers on the bus, then starts the API. A watchdog process exits (and takes the container with it) if any unit dies or `/api/health` fails. The container needs host cgroups and `SYS_ADMIN`, not `--privileged` — privileged systemd flushes host netfilter and takes down Docker networking.

```bash
# After the image builds, backends stay in compose; kebab is the systemd container.
docker compose -f deploy/docker-compose.prod-ms.yml up
docker compose -f deploy/docker-compose.prod-os.yml up
# Compare image size, RSS, and time to /api/health:
./deploy/benchmark.sh
```

## Accessibility

kebab targets **WCAG 2.1 AA**, the standard the ADA is enforced against.

```bash
moon run e2e:a11y
```

The gate runs two suites against the real UI, in dark, light, and a 320px
viewport:

- `apps/e2e/a11y/a11y.spec.ts` scans every surface (login, listing, article,
  search modal, account and notification popovers, review queue and detail,
  settings, feedback triage, control) with axe-core, and fails on any
  violation of `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, or `best-practice`.
- `apps/e2e/a11y/a11y-keyboard.spec.ts` covers what a rule engine cannot see:
  the skip link, per-route document titles, the route-change announcement,
  focus trapping and restoration in the search modal and popovers, keyboard
  operation of the walkthrough player, and reflow at 320px.

Colour is checked twice. `ThemeContrastTests` asserts the palette the API
ships clears 4.5:1 on the page background, on each tinted chip fill, and for
accent-button ink, so a regression fails a unit test rather than waiting for a
browser. **A tenant that overrides `KEBAB_TENANT_THEME` owns that check for its
own palette** — the tests only cover the shipped defaults.

Two known gaps, both deliberate:

- Walkthrough videos ship with captions but no separate audio description
  (WCAG 1.2.5). The article body carries the same steps as text and
  screenshots, so the video is a media alternative for text; label it that way
  in any conformance claim.
- An article's rendered markdown repeats its title as an `<h1>`, so article
  pages have two level-one headings. Valid, but the body heading would be
  better demoted to `<h2>`.

## Layout

```
.moon/          workspace, toolchains, inherited tasks
.prototools     Node, npm, and moon pins
apps/web        Angular reader, review, and account surfaces
apps/e2e        Playwright living-docs captures
src/            domain, contract, application, bus, API
tests/          domain, contract, application, and HTTP suites
plugins/        NATS sidecars (memory, sqlserver, azure, mongodb-ts, gcs-ts, entra-auth, better-auth, …)
deploy/         systemd production images (Microsoft and open stack)
scripts/        deps, seed, capture, prod image wrappers
```

Each deployable has its own `moon.yml`. Shared .NET settings live in `Directory.Build.props` and `.editorconfig` at the repo root so every csproj inherits them. Angular stays per-project (`apps/web`) — moon's Angular guide, and `ng`, expect config next to the app.

## CI

`.github/workflows/ci.yml` installs proto + moon via `moonrepo/setup-toolchain`, restores the .NET SDK from `global.json`, and runs `moon ci`.
