# kebab

White-label living-documentation knowledge base — the **.NET + Angular** port
of the Rust/clio reference implementation. Capture runs from deterministic
end-to-end tests are ingested through a strict machine contract, move through a
GitHub-PR-style review, and publish to readers. An article is stale the moment
its generating test fails — freshness comes from CI verification, not a
calendar.

The port keeps the reference's externally observable contract: the ingest
surface (JSON / zip / multipart, byte caps, first-offender validation
messages), the generated Markdown bytes (locked against goldens produced by
clio's own generator), the six-status revision state machine, the derived
review state, and the three-role gate. Everything tenant-specific — branding,
theme, registries, auth, storage — sits behind configuration or a port
interface.

Backend: ASP.NET Core (`net10.0`). Frontend: Angular 19,
standalone components and signals throughout.

See `docs/port/dotnet-angular-port-prompt.md` for the port specification this
tree was built against.

## Prerequisites

The solution targets **.NET 10** (`Directory.Build.props`).

- **Building and testing require the .NET 10 SDK.**
- **Node 20+ and npm** for the Angular frontend. Living-docs polish
  (`kebab:docs-capture`) is intended for **Node 22 LTS**. Node 25 can
  SIGSEGV native Kokoro (`onnxruntime-node`). kokoro-js in Node only
  accepts the `cpu` device (`wasm` is browser-only).
- **MongoDB is not required.** The default repository is in-memory; the Mongo
  adapter's conformance tests download and run an ephemeral `mongod`
  themselves (EphemeralMongo).

## Configuration

Every setting is an environment variable. For local work, copy the annotated
example and edit it:

```bash
cp .env.example .env
```

The server reads `.env` from the working directory or the nearest ancestor
(the walk stops at the first hit, or at the repository root). An exported
environment variable always wins over `.env`, so a deployment's real
environment is never silently overridden by a file left in the tree. `.env` is
gitignored and is a development convenience only. A missing `.env` is normal
and silent; a malformed line fails startup rather than booting with settings
you believed had been read.

JSON-valued settings (`KEBAB_DEV_TOKENS`, `KEBAB_JWT_ROLE_MAP`,
`KEBAB_TENANT_THEME`) must be single-quoted in `.env` so their inner double
quotes survive parsing.

## Layout

```
src/
  Kebab.Domain            framework-free aggregates: article, revisions, the
                          six-status state machine, merge gate, §10 records,
                          repository ports — no ASP.NET, no Mongo, no JSON
  Kebab.Contract          steps.json validation (first-offender messages) and
                          the byte-exact Markdown generator; stands alone,
                          referencing nothing
  Kebab.Application       ingest, workflow, reader, and record services; the
                          event announcer and its JSON Schema
  Kebab.Infrastructure.*  host adapters: Bus (loopback request-reply + plugin
                          contracts; NATS later), Assets, Auth (static / JWT)
  Kebab.Api               composition root, the two controllers (machine and
                          human surfaces), tenant identity — no persistence
                          project references
plugins/                  one project per persistence plugin, loaded by id
                          from KEBAB_PLUGIN_DIR: memory, mongodb, sqlserver,
                          azure, gcs, filesystem (.NET); mongodb-ts, gcs-ts
                          (TypeScript envelope bodies until NATS)
web/                      Angular reader, review, and account surfaces
e2e/                      Playwright living-docs captures (Clio-style producer)
tests/                    domain, contract, application, and HTTP suites
```

Persistence documents, domain records, and API DTOs are separate types —
Mongo shapes never leak into the domain, and the domain never serializes
itself.

The API process never talks to a database or disk as `IArticleRepository` /
`IAssetStore`. Application services call those ports; the composition root
binds **bus clients**. A data plugin (in-process today) subscribes to
`kebab.data.*` and forwards to inner stores. The host loads that plugin by
`KEBAB_DATA_PLUGIN` (id, assembly name, or path; `KEBAB_REPOSITORY` is an
alias). It does not switch on vendor names — a third-party DLL that
implements `IDataPlugin` is enough. Asset bytes travel on an object-store
port (the loopback analog of a JetStream Object Store), not as JSON on the
request-reply subjects; `KEBAB_OBJECT_PLUGIN` / `KEBAB_ASSET_STORE` select
the object plugin the same way. `KEBAB_BUS` defaults to `loopback` so tests
and `kebab:dev-api` stay one process with no broker. Compose selects `nats`
(`KEBAB_NATS_URL=nats://127.0.0.1:4222`); the in-process data plugin still
answers `kebab.data.*` inside the API, but those subjects (and
`kebab.events.*`) go through the broker. TypeScript MongoDB and GCS plugin
bodies speak the same envelope and are proven against `mongodb-memory-server`
and fake-gcs-server; they attach as out-of-process responders on that bus.

## Tasks

```bash
moon run kebab:build        # dotnet build kebab.sln
moon run kebab:test         # dotnet test kebab.sln
moon run kebab:format       # dotnet format --verify-no-changes
moon run kebab:lint         # eslint web/src --max-warnings=0
moon run kebab:web-test     # node --test  (markdown pipeline)
moon run kebab:web-format   # prettier --check web/src
moon run kebab:web-build    # ng build
moon run kebab:run          # API only (production-style)
moon run kebab:dev-api      # API on :3000 (long-running)
moon run kebab:dev-ui       # Angular on :4200, proxied to the API
moon run kebab:dev          # API + UI together
moon run kebab:seed         # sample published + in-review fixtures (API must be up)
moon run kebab:docs-e2e     # Playwright living-docs locators (no ingest)
moon run kebab:docs-capture # capture how-tos, Argo-polish media, ingest zip
```

From the repository root those names are unique, so `moon run dev`, `moon run dev-api`, and `moon run dev-ui` resolve to kebab as well.

## Run locally

```bash
cp .env.example .env
moon run kebab:dev
```

That starts the API on `http://127.0.0.1:3000` and the Angular app on
`http://127.0.0.1:4200`. Open **the UI**, not the API. `kebab:dev-ui` runs
`ng serve` with a proxy (`proxy.conf.json`) that forwards `/api`,
`/config.json`, and `/assets` to :3000. To run one half:

```bash
moon run kebab:dev-api
moon run kebab:dev-ui
```

Then load sample articles (the default store is in-memory, so do this after
the API is up, and again if you restart it):

```bash
moon run kebab:seed
moon run kebab:docs-capture
```

`kebab:seed` posts the helper fixtures under `scripts/articles/` — JSON
without screenshots, allowed by the ingest contract:

- **Credentialing** (published) — a sample document-request walkthrough so
  the reader listing is not empty
- **Logs** (in review) — a sample template change waiting in Review

Getting Started how-tos are **not** hand-written JSON. They are Playwright
living-docs captures (`e2e/specs/*.docs.spec.ts`), the same producer contract
as Loki's `clio-docs-e2e`: the spec drives the real UI, `StepRecorder` writes
`steps.json` plus numbered PNGs (fonts ready, motion frozen), and Playwright
records a raw WebM. After the suite, `npm --prefix e2e run polish` runs the
pinned Argo adapter (Kokoro `af_heart`, freeze/hold so narration fits, lower
thirds, H.264 MP4 + VTT, retimed `startMs`) and POSTs the zip
(`steps.json` + PNGs + mp4 + vtt) to `/api/ingest`. A polish failure does
not ingest the silent raw recording. `CAPTURE_DOCS=1` turns recording on;
`KEBAB_DOCS_PUBLISH=1` (set by `kebab:docs-capture`) then approves and
publishes. Omit that flag to land the capture as an In Review draft.
Playwright's webServer is torn down when capture ends, so `docs-capture`
starts the API itself (or reuses `moon run kebab:dev`) and keeps it up
through polish. Polish writes every zip first, then ingests; a dead API
no longer blocks Argo. Each article polishes in its own process so Kokoro
can release memory between videos.
Kokoro uses `engines.kokoro({ device: "cpu" })`. Transformers.js in Node
does not support `wasm` (that device is browser-only) and fails with
`Unsupported device: "wasm"`. Native `onnxruntime-node` still SIGSEGVs on
Node 25 and when npm skipped install scripts — prefer **Node 22 LTS**.
`KEBAB_TTS_DEVICE=wasm` is retried as `cpu` when Kokoro rejects the device.
The first polish downloads the local Kokoro model. ffmpeg **and** ffprobe
are required (`brew install ffmpeg` installs both). Moon's task PATH often
omits Homebrew; the polish adapter looks in `/opt/homebrew/bin` and
`/usr/local/bin` as well.
Set `KEBAB_DOCS_INGEST=0` on polish to write zips without posting.

- **Getting Started** (published by docs-capture) — Access the knowledge
  base, Complete a review, Configure your profile

Seed and capture read `KEBAB_INGEST_TOKEN` / `KEBAB_PUBLISH_TOKEN` the same
way the API does: a non-empty process environment variable, then `.env`, then
`.env.example`, then the built-in `dev-*-token` defaults. A 401 means those
tokens do not match the running API — restart `kebab:dev-api` after editing
`.env`, and unset a stale exported `KEBAB_INGEST_TOKEN` in the shell.

## Sign in

Auth is a plugin, the same way persistence is. The API loads
`IAuthPlugin` by id (`KEBAB_AUTH_PLUGIN`, with `KEBAB_AUTH` as an alias) and
never names a vendor type. Plugins that ship under `plugins/`: `memory` (alias `static`), `jwt`,
`better-auth`, `entra`. Cookie issuance stays on the host.

1. Run `moon run kebab:dev` (API :3000, UI :4200).
2. Open **http://localhost:4200/login** — the Angular app, not the API.
3. Sign in with a Development account (or click one of the rows at the bottom
   of the form; they submit login, they are not external links):

| email | password | role |
|---|---|---|
| rhea@kebab.local | reader | Reader |
| rae@kebab.local | reviewer | Reviewer |
| ada@kebab.local | admin | Admin |
| root@kebab.local | root | Root |

Root opens `/control`, a control panel that overlays copy, chrome, and a logo
on the compiled defaults. Overlays persist in the data plugin; a missing row
is a no-op.

`POST /api/auth/login` issues an HttpOnly `kebab.sid` cookie (12h,
SameSite=Lax). The SPA sends that cookie on every `/api` call
(`withCredentials`). There is no paste-token field and the session is not
stored in localStorage. `POST /api/auth/logout` clears the cookie.

Bearer tokens still work for tests, ingest, and this seed script. When both a
cookie and `Authorization` are present, the header wins.

`KEBAB_AUTH_PLUGIN` (alias `KEBAB_AUTH`):

- `memory` / `static` — `KEBAB_DEV_TOKENS` maps bearer tokens to sessions.
  Each entry may include `email` and `password` for the login form; if
  `password` is omitted, the map key is the password. The bundled Development
  accounts (only when `KEBAB_DEV_TOKENS` is unset **and**
  `ASPNETCORE_ENVIRONMENT` is Development):

  | email | password | role | bearer key |
  |---|---|---|---|
  | rhea@kebab.local | reader | Reader | `dev-reader` |
  | rae@kebab.local | reviewer | Reviewer | `dev-reviewer` |
  | ada@kebab.local | admin | Admin | `dev-admin` |
  | root@kebab.local | root | Root | `dev-root` |

  `GET /api/auth/demo` lists those accounts **in Development only** so the
  login page can offer shortcuts. It is 404 anywhere else, and passwords are
  never placed on `/config.json`.
- `jwt` — HS256 against `KEBAB_JWT_SECRET`; roles read from
  `KEBAB_JWT_ROLES_CLAIM` (default `roles`). When `KEBAB_JWT_ROLE_MAP` is
  configured it is exhaustive: claim values it does not name grant nothing.
  The login form treats the password field as the JWT.
- `better-auth` — the API verifies email/password against a Better Auth
  process (the Docker image in `plugins/better-auth/server`, started by
  `docker-compose.mongodb.yml`). The host still issues `kebab.sid`. Point
  `KEBAB_BETTER_AUTH_URL` at that process.
- `entra` — the API verifies Microsoft Entra v2.0 JWTs against the tenant
  JWKS (`oid`/`sub`, `name`, `preferred_username`/`upn`/`email`, `roles`)
  and signs in through the resource-owner password grant. Point
  `KEBAB_ENTRA_AUTHORITY` at a real tenant or the compose emulator
  (`ghcr.io/calvinchengx/entra-emulator`). `KEBAB_ENTRA_ROLE_MAP` is
  exhaustive when set, the same way the jwt plugin is; email keys cover
  emulator accounts whose tokens omit app roles. The host still issues
  `kebab.sid`.

## Docker Compose

There are two stacks. Do not run them at the same time — both bind NATS on
:4222. The kebab API and Angular app still run on the host; compose does
not start `kebab:dev-api`. Rebuild the API after copying an env file so
plugin NuGet assemblies land in the host `plugins/` folder. The login page
shows the loaded plugin id.

### SQL Server, Azurite, NATS, Entra emulator

```bash
docker compose up -d
cp .env.compose .env
moon run kebab:dev
```

That starts SQL Server (kebab data), Azurite (blobs, including the control-
panel logo and ingest zip media), NATS on :4222, and a Microsoft Entra
emulator (HTTP on :8443, seeded with the kebab demo users). Living-docs
polish (`npm --prefix e2e run polish`) posts those zips at the host API;
Azurite must be listening (`docker compose up -d --force-recreate azurite`)
or ingest returns 500. Compose pins Azurite 3.35.0 with
`--skipApiVersionCheck` so the Azure blob SDK's `x-ms-version` is accepted.
`.env.compose` selects `sqlserver`, `azure`, `nats`, and the `entra` auth
plugin.

Watch what the API publishes on the bus:

```bash
docker compose logs -f nats-log
```

### MongoDB, fake GCS, NATS, Better Auth

```bash
docker compose -f docker-compose.mongodb.yml up -d
cp .env.compose.mongodb .env
moon run kebab:dev
```

That starts MongoDB (kebab data), fake-gcs-server on :4443 (blobs, including
the control-panel logo and ingest zip media), NATS on :4222, and Better Auth
on :3301 (seeded with the kebab demo users). `.env.compose.mongodb` selects
`mongodb`, `gcs`, `nats`, and the `better-auth` plugin. Watch the bus with
`docker compose -f docker-compose.mongodb.yml logs -f nats-log`.

NATS monitoring is on `http://127.0.0.1:8222` in either stack.

Cookie signing uses `KEBAB_SESSION_SECRET`, then `KEBAB_JWT_SECRET`, then a
Development-only fallback. The secret must be at least 32 characters.

Machine tokens, accepted bare or as `Bearer <token>` (not used by the login
form):

- ingest / verification: `KEBAB_INGEST_TOKEN` (`dev-ingest-token` in the
  example file)
- publish: `KEBAB_PUBLISH_TOKEN` (`dev-publish-token`) — the ingest token
  deliberately does not authorize publish

With either token unset, its routes return **503**, distinguishing "not
configured" from "bad credentials".

## Frontend

The reader is a client-rendered Angular app. Sign in at `/login`. Routes:

- `/` — published listing, sticky category rail, All/Saved, navy search
  banner, ⌘K palette (arrow keys, Enter, Esc, focus trap) with request-an-
  article on zero results
- `/articles/{slug}` — byline, collapsible what-changed / version history,
  branded walkthrough player, follow / save / print, helpfulness, feedback
- `/reviews` and `/reviews/{articleId}` — Clio-style queue (notes, awaiting
  publish + Publish all, re-verification reasons), one verdict card, Diff/Full
  preview, changed-sections default on, reviewers + versions rail, export menu
- `/feedback` — admin triage of reader feedback and article requests
- `/settings` — profile, Light/Dark appearance, inbox
- `/control` — Root-only appearance overlays (logo, nav/copy, KB chrome)

There is no anonymous surface. The navy banner stays navy in both themes;
print output is forced light and hides chrome. Branding comes from
`/config.json` (`logoText`, `logoUrl`, palettes, copy, KB chrome) — never a
tenant PNG baked into the bundle. A Root operator can overlay those values
from `/control`; unset fields keep the compiled defaults. The only localStorage key is the theme choice (`kebab.theme`).

**The markdown pipeline is escape-first.** An article body is parsed into
typed blocks (`clio-video` / `clio-notification` / `clio-standards` fences
become structured components; a fence with malformed JSON degrades to escaped
text). Everything else is HTML-escaped *before* any tags are constructed, so
article-authored markup can only ever render as text — Angular's `innerHTML`
sanitizer is the second gate, not the first. The renderer covers exactly the
construct set the server generator emits (headings, bold, images, blockquotes,
the notifications table, lists, rules); URLs in image sources, video sources,
and inbox links pass a scheme check (relative or http(s) only) before they are
used. `npm test` pins all of it.

To serve a production bundle from the API instead, build it and rebuild the
API — everything is then on :3000:

```bash
cd web && npm run build
cd .. && dotnet build src/Kebab.Api
```

The build copies `web/dist/kebab-web/browser/` into `src/Kebab.Api/wwwroot/`
when it exists. Unknown paths fall back to `index.html` so article URLs
deep-link — except under `/api`, where an unknown route is a JSON 404, never
a page of HTML.

## Machine contract

`POST /api/ingest` accepts three shapes, dispatched on content type:

- `application/json` — a bare `steps.json`; screenshots may be omitted
- `application/zip` / `x-zip-compressed` — `steps.json` plus assets, keyed by
  **basename only** (a zip entry's path collapses to its final segment, which
  is also the zip-slip defense); every referenced screenshot must be present
- `multipart/form-data` — the same zip as a form file

Caps, enforced per request: 100 MiB body, 512 zip entries, 64 MiB per entry,
256 MiB total. Declared sizes are used only as a cheap fast-fail; the real
limits are enforced **during** inflation with a bounded copy, so a zip bomb
whose central directory lies is cut off at the cap rather than trusted.
Validation failures report the first offender with the reference
implementation's exact message shapes. Re-posting the same `sourceRunId`
dedupes; re-posting identical content (with or without media) is detected and
returns `noChange` instead of appending a revision.

`POST /api/publish` drives an approved revision to Published as the pipeline
actor. `POST /api/verification` (ingest token, 5 MiB cap) records pass/fail
outcomes per slug — latest wins, and that is what makes a published article
read as stale.

## Tenant identity

`GET /config.json` (unauthenticated) serves what the frontend boots against:
`appTitle`, `logoText`, `docIdPrefix` (default `KB`), `supportContact`, and
`theme.light` / `theme.dark` — two complete 25-token palettes. The frontend
injects them as `--kb-*` custom properties (the name mapping is mechanical,
camelCase → kebab-case), so restyling a tenant is a config change, not a
build.

**Merge rule.** A tenant names as few tokens as it likes; every unnamed token
keeps the bundled default *for that mode*, folded in token by token, so what
`/config.json` serves is always both palettes in full and a half-written
override can never leave text the color of its background. Configure with:

```bash
KEBAB_TENANT_APP_TITLE="Acme Operations"
KEBAB_TENANT_LOGO_TEXT="ACME"
KEBAB_TENANT_DOC_ID_PREFIX="OPS"
KEBAB_TENANT_SUPPORT_CONTACT="docs@acme.test"
KEBAB_TENANT_THEME='{"light":{"accent":"#003366"},"dark":{"accent":"#66aaff"}}'
KEBAB_TENANT_THEME_LIGHT='{"bg":"#fafafa"}'   # per-mode variables win over
KEBAB_TENANT_THEME_DARK='{"bg":"#0b1220"}'    # the combined KEBAB_TENANT_THEME
```

The registries the validator checks captures against are also tenant
configuration: `KEBAB_NOTIFICATION_CATALOG` and `KEBAB_STANDARDS_REGISTRY`
point at JSON files in the bundled files' shape; unset, the bundled defaults
apply.

## Assets

Screenshots and video land in the file plugin: an in-memory object store by
default, filesystem when `KEBAB_ASSET_DIR` is set, or whatever object plugin
`KEBAB_OBJECT_PLUGIN` names (`azure` talks to Azure Blob / Azurite; `gcs`
talks to GCS / fake-gcs-server). The HTTP
surface is
unchanged — they are served from `/assets/{key}` with content types inferred
from the extension. The route is deliberately unauthenticated — `<img>` and
`<video>` cannot attach a session cookie's sibling `Authorization` header,
and we do not gate assets on the session cookie either — so asset URLs are
unguessable-by-construction (`{slug}/{revisionId}/{filename}`) rather than
gated. The filesystem body resolves every key against its root and refuses
anything that would escape it.


## Publish a persistence plugin

The API is not a catalog of databases. To add Postgres, S3, or anything else:

1. Reference `Kebab.Infrastructure.Bus` (the contract assembly).
2. Export a public parameterless type that implements `IDataPlugin` and/or
   `IObjectPlugin`. `Id` is what operators put in config. `Create` reads
   `PluginContext` for *your* keys — the host never interprets them.
3. Ship the DLL, its `.deps.json`, and `runtimes/` in `KEBAB_PLUGIN_DIR` (the API copies
   plugins that ship in this repo into a per-plugin folder next to the host at
   build time, including NuGet lock-file assemblies and RID-specific assets
   such as Microsoft.Data.SqlClient on macOS/Linux). Names
   `Kebab.Plugin.*.dll` / `Kebab.Infrastructure.*.dll` are scanned
   automatically, including one directory of subfolders; any other DLL in
   the plugin directory is eligible. Projects that ship in this repo live under `plugins/`
   and do not appear in `Kebab.Api.csproj`.
4. Set `KEBAB_DATA_PLUGIN` / `KEBAB_OBJECT_PLUGIN` to the plugin id, the
   assembly name, or a path to the DLL. `KEBAB_REPOSITORY` and
   `KEBAB_ASSET_STORE` remain aliases.

Out-of-process plugins (TypeScript, Python) use the same request/reply
envelope on `kebab.data.*`. They are not loaded into this process; they wait
on `KEBAB_BUS=nats`.

## Events

Every committed domain fact publishes one event — nine types, validated
against `src/Kebab.Application/Events/kebab-events.v1.schema.json` — after
the write lands, never before. `IEventPublisher` publishes JSON envelopes on
`kebab.events.{aggregateType}.{id}` (dots in the id escaped to `~`). The
loopback bus delivers in-process; `KEBAB_BUS=nats` publishes the same JSON
on the compose broker (`docker compose logs -f nats-log`). Application tests
that construct `MemoryEventPublisher` directly still cover sequencing without
a bus.

## Tests

```bash
dotnet test kebab.sln     # every suite, on net10.0
cd web && npm test        # markdown pipeline, in Node's test runner
moon run kebab:plugin-test  # TypeScript MongoDB + GCS plugin bodies
```

What the suites pin, beyond the usual:

- **Goldens** — generated Markdown byte-equal to clio's own output for five
  fixture articles, plus determinism against asset-map insertion order.
- **The transition matrix** — the full legal × illegal product for all six
  statuses, mirrored against the exported table.
- **Merge gate** — approvals countdown, changes-requested blocking, and the
  GitHub semantic that a comment never dismisses a standing approval.
- **Role gates over HTTP** — a table-driven matrix of every human route ×
  {anonymous, reader, reviewer, admin}.
- **Repository conformance** — memory, Mongo, and SQL Server plugin bodies
  proven indistinguishable (round-trips, listing order, miss paths, unique
  slug on create and save). Mongo uses an ephemeral `mongod`; SQL Server uses
  the official Microsoft image via Testcontainers. Azure Blob is proven
  against Azurite. GCS is loaded by plugin id; a closed emulator endpoint is
  a backend failure. TypeScript MongoDB and GCS bodies use `mongodb-memory-server`
  and fake-gcs-server. The same article/record semantics are also proven
  through loopback bus clients so the plugin boundary cannot drift from the
  inner stores.
- **Zip safety** — refusal above every cap, acceptance at the limit, and
  hostile inputs: forged declared sizes, traversal paths, duplicate basenames.
- **Auth** — timing-safe machine-token comparison, bare-vs-Bearer parsing,
  real HS256 tokens through the JWT verifier (wrong secret, expiry, missing
  subject, role-map exhaustiveness), and email/password login that issues an
  HttpOnly session cookie.
- **Hermeticity** — the HTTP suites configure themselves entirely in-memory
  (loopback bus, memory plugin bodies); a developer's `.env` or exported
  variables cannot change their outcome.

## Quality gate

All of it must exit clean:

```bash
dotnet build kebab.sln                        # warnings are errors, analyzers on
dotnet test kebab.sln
dotnet format kebab.sln --verify-no-changes
cd web
npx eslint src --max-warnings=0
npx prettier --check src
npm test
npm run build
```

## Known gaps

Deliberate, not accidental:

- Profile photos are referenced by storage key; the upload endpoint stores
  bytes but there is no image processing or CDN story.
- List endpoints return full result sets — the reference contract has no
  pagination, so neither does the port.
- Events are published on the bus (`kebab.events.*`); compose's `nats-log`
  sidecar prints them. JetStream persistence and out-of-process TypeScript
  responders are not wired yet.
- Descope (or another hosted IdP) as a third `KEBAB_AUTH` mode is not wired;
  JWT verification covers an existing token issuer, and Development uses
  email/password against the static map.
