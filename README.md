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

The repo project is the default, so the repo-wide tasks need no prefix; the API's own tasks live under `api:`.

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
moon run api:run          # API only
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
moon run local-up         # whole open stack in Docker on :8080 (Mongo + GCS + kebab)
moon run local-down       # stop it and drop the MongoDB volume
moon run build-cloudrun   # Cloud Run image: same stack, supervisor instead of systemd
moon run deploy-cloudrun  # build, push, and apply the Cloud Run service
moon run deploy-check     # fail if the systemd units drift from infra/services.json
moon run deploy-test      # manifest and supervisor tests
```

`build-prod-ms` and `build-prod-os` publish the Angular SPA into the API, then pack NATS, the three sidecars, and the API into one image. systemd starts NATS, waits until each sidecar answers on the bus, then starts the API. A watchdog process exits (and takes the container with it) if any unit dies or `/api/health` fails. The container needs host cgroups and `SYS_ADMIN`, not `--privileged` — privileged systemd flushes host netfilter and takes down Docker networking.

```bash
# After the image builds, backends stay in compose; kebab is the systemd container.
docker compose -f infra/docker-compose.prod-ms.yml up
docker compose -f infra/docker-compose.prod-os.yml up
# Compare image size, RSS, and time to /api/health:
./infra/benchmark.sh
```

## Deployment

`infra/services.json` is the single source of truth for the process topology:
what runs, in what order, which probe proves it ready, and which environment
each one needs. Two things read it.

| target | PID 1 | built by |
| --- | --- | --- |
| VM, GKE, Compute Engine, compose | systemd | `moon run build-prod-os` (`--target systemd`) |
| Cloud Run | `infra/supervisor/init.mjs` | `moon run build-cloudrun` (`--target cloudrun`) |

The systemd units under `infra/*/systemd/` are **generated**. Edit
`infra/services.json` and re-render:

```bash
./infra/render-systemd.sh
```

`moon run deploy-check` fails the build if they drift. `moon run deploy-test`
covers the manifest and drives the supervisor against a stub stack, including
every way the container is supposed to die.

Both runtimes enforce the same contract: a service that exits, or a probe that
stays red past the failure limit, takes PID 1 down with a non-zero exit. An
unhealthy container is a stopped container.

### Running the whole stack locally

```bash
moon run local-up      # or: docker compose -f infra/docker-compose.local.yml up --build
```

MongoDB, a fake Cloud Storage, and kebab itself with NATS and all three
sidecars in one container. The API is on **http://127.0.0.1:8080** and MongoDB
on `27017` so you can point `mongosh` at it. The demo accounts from
`infra/os/env` are seeded on first start.

It builds the Cloud Run image, so it needs no cgroup mount and no `SYS_ADMIN`
and runs on Docker Desktop as-is. `infra/docker-compose.prod-os.yml` runs the
systemd image instead and wants a Linux host.

The container is capped at 1 GB on purpose. .NET reads the cgroup limit to size
its garbage collector, and with no limit it sees the whole host, gives Server GC
one heap per core, and grows to roughly 1.8 GB with nothing to force a
collection. Capped, the same workload settles near 150 MB. Set a limit wherever
this image runs; Cloud Run always sets one.

`docker compose ps` reports kebab unhealthy, then exited `1`, if a sidecar dies
or `/api/health` goes red. The backends stay up so you can read the logs:

```bash
docker compose -f infra/docker-compose.local.yml logs kebab
```

### Cloud Run

systemd cannot be PID 1 on Cloud Run — it needs `SYS_ADMIN` and a writable
cgroup mount, and Cloud Run grants neither. `infra/supervisor/init.mjs` stands
in. It reads the same manifest, starts the same services in the same order,
runs the same probe scripts, and applies the same watchdog rule.

Cloud Run picks the ingress port and passes it as `PORT`. The supervisor moves
the API onto it using the `portEnv` template in the manifest, and leaves the
sidecars on their own ports — the Better Auth sidecar pins `PORT=3301` for
itself so Cloud Run's value cannot reach it.

```bash
gcloud auth login
cp infra/cloudrun/config.example.env infra/cloudrun/config.env
$EDITOR infra/cloudrun/config.env          # PROJECT_ID, REGION, BUCKET, ...

./infra/cloudrun/bootstrap.sh              # one time: APIs, registry, bucket, SA, secrets
printf '%s' 'mongodb+srv://...' \
  | gcloud secrets versions add kebab-mongo-url --data-file=-

./infra/cloudrun/deploy.sh --preflight     # checks everything, changes nothing
./infra/cloudrun/deploy.sh                 # build on Cloud Build, push, apply
```

`bootstrap.sh` is idempotent and generates every secret except the MongoDB
connection string. It does not provision MongoDB; point it at Atlas or your own
cluster.

Run `--preflight` first. It verifies the project, the enabled APIs, the
registry, the bucket, the service account, and that every secret has an enabled
version, then exits non-zero listing what is wrong. A secret that exists with no
version deploys cleanly and crashes on first read, which is why it checks
versions rather than existence.

The build runs on Cloud Build by default. Cloud Run is amd64-only, so building
on an Apple Silicon machine means qemu emulation and a long wait; `--local-build`
does that anyway when you want the image locally. `.gcloudignore` keeps the
source upload at roughly 29 MB rather than the 1.9 GB the working tree weighs.

The service deploys **private**. `deploy.sh --public` grants `allUsers` the
invoker role as a separate, explicit step, because opening a service to the
internet should not be a side effect of shipping a revision.

The deployment targets are Cloud Run for compute, Cloud Storage for objects,
MongoDB for content, and Better Auth for identity. Better Auth stores its state
in MongoDB (`KEBAB_AUTH_STORE=mongodb`), not on the container's disk: a Cloud
Run instance is ephemeral and horizontally scaled, so a local SQLite file would
be lost on every cold start and diverge between instances. SQLite remains the
default for `moon run dev` and the unit tests.

Demo seeding is off in the Cloud Run service. `BETTER_AUTH_SEED` there is `[]`,
because seeding would recreate the four known-password demo accounts on every
cold start. That leaves a fresh deployment with no way to sign in, so create the
first account yourself:

```bash
./infra/cloudrun/create-user.sh --role Root
```

It prompts for email, name and password, reads the connection string and the
auth secret out of Secret Manager so neither is pasted or echoed, and writes
through the same better-auth path the sidecar uses at startup. Hand-writing user
documents into MongoDB would mean reimplementing scrypt salting against a schema
that belongs to better-auth.

Re-running it for an existing address updates the name and role and leaves the
password alone, and says so. It is not a password reset.

Two things to know before scaling past one instance. Each instance runs its own
NATS and its own sidecars, so the bus is per-instance — fine today, because
nothing in the repo subscribes to `kebab.events.*` and only the ingress port is
reachable, but an external event consumer would see one instance's traffic
rather than all of it. And `BusEventPublisher` keeps per-aggregate sequence
numbers in memory, so those restart per instance. Content, objects, and auth
are all in MongoDB and Cloud Storage and are unaffected.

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
apps/api        Kebab HTTP API
apps/web        Angular reader, review, and account surfaces
apps/e2e        Playwright living-docs captures
apps/sidecar-*  NATS sidecars (memory, sqlserver, azure, mongodb, gcs, entra-auth, better-auth, …)
libs/           domain, contract, application, bus, and the tests beside them
tests/          the integration suite spanning the API and the sidecars
infra/          services.json topology, generated systemd units, Cloud Run supervisor
tools/          deps, seed, capture, prod image wrappers
docs/           plans
```

Each deployable has its own `moon.yml`. Shared .NET settings live in `Directory.Build.props` and `.editorconfig` at the repo root so every csproj inherits them. Angular stays per-project (`apps/web`) — moon's Angular guide, and `ng`, expect config next to the app.

## CI

`.github/workflows/ci.yml` installs proto + moon via `moonrepo/setup-toolchain`, restores the .NET SDK from `global.json`, and runs `moon ci`.
