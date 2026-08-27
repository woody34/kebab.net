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
- **MongoDB is not required for kebab:dev.** The default bus is loopback with
  in-memory consumers. `docker-compose.yml` runs SQL Server, Azurite, NATS, and
  Entra sidecars; `docker-compose.mongodb.yml` runs MongoDB, fake-gcs-server,
  NATS, and Better Auth. Either stack is `KEBAB_BUS=nats`.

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
  Kebab.Infrastructure.Bus          host adapters: Bus (loopback request-reply +
                                    NATS; the API produces, sidecars consume),
                                    Assets, Auth cookies
  Kebab.Infrastructure.Memory       in-memory stores for loopback consumers
  Kebab.Infrastructure.MemoryAuth   in-memory verifier for loopback auth
  Kebab.Api               composition root, the two controllers (machine and
                          human surfaces), tenant identity — no persistence
                          vendor
plugins/                  out-of-process sidecars the API never loads:
                          sqlserver, azure, filesystem, jwt-auth, entra-auth,
                          mongodb-ts, gcs-ts, better-auth/server
web/                      Angular reader, review, and account surfaces
e2e/                      Playwright living-docs captures (Clio-style producer)
tests/                    domain, contract, application, and HTTP suites
```

Persistence documents, domain records, and API DTOs are separate types —
Mongo shapes never leak into the domain, and the domain never serializes
itself.

The API process never talks to a database or disk as `IArticleRepository` /
`IAssetStore`. Application services call those ports; the composition root
binds **bus clients**. The API only **produces** on `kebab.data.*`,
`kebab.objects.*`, `kebab.auth.*`, and `kebab.events.*`. Sidecars **consume**.
`KEBAB_BUS` defaults to `loopback` so tests and `kebab:dev-api` stay one
process with in-memory consumers and no broker. Compose selects `nats`
(`KEBAB_NATS_URL=nats://127.0.0.1:4222`). Default compose replies with SQL,
Azure Blob, and Entra; Mongo compose replies with mongodb-ts, gcs-ts, and
Better Auth. In-process plugins (DLL load by id, `KEBAB_*_PLUGIN`) were
removed. A leftover plugin id fails at startup.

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
`http://127.0.0.1:4200`. Open **the UI**, not the API. `kebab:dev-ui` waits
until `/api/health` answers, then runs `ng serve` with a proxy
(`proxy.conf.json`) that forwards `/api`, `/config.json`, and `/assets` to
:3000. To run one half:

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

Auth is a sidecar, the same way persistence is. The API produces on
`kebab.auth.signIn` / `kebab.auth.verify` and never names a vendor type.
Cookie issuance stays on the host. `GET /api/auth/plugin` reports `sidecar`.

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
on the compiled defaults. Overlays persist in the data sidecar; a missing row
is a no-op.

`POST /api/auth/login` issues an HttpOnly `kebab.sid` cookie (12h,
SameSite=Lax). The SPA sends that cookie on every `/api` call
(`withCredentials`). There is no paste-token field and the session is not
stored in localStorage. `POST /api/auth/logout` clears the cookie.

Bearer tokens still work for tests, ingest, and this seed script. When both a
cookie and `Authorization` are present, the header wins.

`KEBAB_BUS=loopback` binds an in-memory auth consumer from `KEBAB_DEV_TOKENS`
(or the bundled Development map). `KEBAB_BUS=nats` expects an auth sidecar —
Entra in `docker-compose.yml`, or Better Auth in `docker-compose.mongodb.yml`.
Demo shortcuts on the login page come from host env (`KEBAB_DEV_TOKENS`,
`KEBAB_BETTER_AUTH_DEMO`, or `KEBAB_ENTRA_DEMO`); passwords are never placed
on `/config.json`. `GET /api/auth/demo` lists those accounts **in Development
only**.

In-process auth plugins (`jwt`, `entra`, HTTP Better Auth client) were
removed. JWT and Entra now run as sidecars on `kebab.auth.*`. Unset
`KEBAB_AUTH_PLUGIN` / `KEBAB_AUTH`; a leftover id fails at startup.

## Docker Compose

Two alternative stacks. The kebab API and Angular app still run on the host;
compose does not start `kebab:dev-api`. The login page shows `sidecar`. Do not
run both compose files at once — they share NATS :4222. Only one data, one
object, and one auth sidecar may join a queue group.

**SQL + Azurite + Entra** (default `docker-compose.yml`):

```bash
docker compose up -d --build
cp .env.compose .env
moon run kebab:dev
```

That starts SQL Server on :1433, Azurite on :10000, NATS on :4222
(`max_payload` 64MiB in `nats.conf`), the Entra emulator on :8443, and three
sidecars:
`data-sidecar` (SQL), `object-sidecar` (Azure Blob), `auth-sidecar` (Entra).
`--build` is required the first time so those sidecar images exist.
`.env.compose` sets `KEBAB_BUS=nats` and `KEBAB_ENTRA_DEMO` for login
shortcuts. `nats-log` watches **events** (`kebab.events.>`) only — a
catch-all `kebab.>` subscriber is not a sidecar, so NATS would wait the full
request timeout instead of returning no-responders. `GET /api/health` stays
**503** until the data, object, and auth sidecars answer; `kebab:dev-ui`
waits for 200. Recreate the stack if nats-log or a leftover sidecar from the
other compose file is still subscribed: `docker compose down && docker compose up -d --build`.
Watch request-reply on the sidecars: `docker compose logs -f data-sidecar auth-sidecar`. Event
traffic: `docker compose logs -f nats-log`. Sign-in still uses `kebab.auth.signIn` request-reply
for the credential check; a successful login then publishes `session.signed-in` on
`kebab.events.session.<uid>`, which nats-log prints.

**Mongo + GCS + Better Auth**:

```bash
docker compose -f docker-compose.mongodb.yml up -d --build
cp .env.compose.mongodb .env
moon run kebab:dev
```

That starts MongoDB, fake-gcs-server on :4443, NATS on :4222, and three
sidecars: `data-sidecar` (mongodb-ts), `object-sidecar` (gcs-ts),
`auth-sidecar` (Better Auth on :3301, HTTP plus `kebab.auth.*`).
`.env.compose.mongodb` sets `KEBAB_BUS=nats`. Mongo and GCS start empty
(Better Auth still seeds the demo logins); after `/api/health` is 200,
`moon run kebab:seed` loads the sample published + in-review articles.

JWT (`plugins/jwt-auth`) and filesystem (`plugins/filesystem`) sidecars have
Dockerfiles for the same subjects. Run one of those instead of Entra/Better
Auth or Azure/GCS — not beside them on the same queue.

NATS monitoring is on `http://127.0.0.1:8222`.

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

Screenshots and video land in the object sidecar: an in-memory consumer on
loopback, or `kebab.objects.put` / `kebab.objects.get` (base64 JSON) when
`KEBAB_BUS=nats`. Default compose uses the Azure Blob sidecar against Azurite.
Compose Mongo uses gcs-ts against fake-gcs-server. The filesystem sidecar
writes under `KEBAB_ASSET_DIR`. The HTTP surface is unchanged — they are
served from `/assets/{key}` with content types inferred from the extension. The route is deliberately unauthenticated —
`<img>` and `<video>` cannot attach a session cookie's sibling `Authorization`
header, and we do not gate assets on the session cookie either — so asset URLs
are unguessable-by-construction (`{slug}/{revisionId}/{filename}`) rather than
gated. The host refuses any key that is not path-safe before it goes on the bus.

A single object put is capped by NATS `max_payload` (64MiB in `nats.conf`), the
same as the zip-entry cap. A 256MiB ingest zip is inflated on the host and
stored as separate objects, not as one bus payload.


## Publish a persistence sidecar

The API is not a catalog of databases. To add Postgres, S3, or anything else:

1. Speak the same request/reply envelope the host already uses
   (`requestId` + `payload` in, `ok` / `body` / `error` out, camelCase JSON).
2. Subscribe with a queue group: `kebab-data` on `kebab.data.>`,
   `kebab-objects` on `kebab.objects.>`, or `kebab-auth` on `kebab.auth.>`.
3. Run that process next to NATS. Point the API at `KEBAB_BUS=nats`. Do not
   load a DLL into the API process.

`plugins/sqlserver`, `plugins/azure`, `plugins/filesystem`, `plugins/jwt-auth`,
`plugins/entra-auth`, `plugins/mongodb-ts`, `plugins/gcs-ts`, and
`plugins/better-auth/server` are the in-tree sidecars.

## Events

Every committed domain fact publishes one event — ten types, validated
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
moon run kebab:plugin-test  # TypeScript MongoDB + GCS + Better Auth sidecar bodies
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
- **Repository conformance** — in-memory loopback stores proven for
  round-trips, listing order, miss paths, unique slug on create and save, and
  the same article/record semantics through bus clients. SQL Server and Azure
  Blob sidecars use Testcontainers (skipped without Docker). JWT and Entra
  verifiers are unit-tested; filesystem objects round-trip a temp directory.
  TypeScript MongoDB and GCS sidecars use `mongodb-memory-server` and
  fake-gcs-server. Better Auth migrates sqlite before seed and answers
  `kebab.auth.*`.
- **Zip safety** — refusal above every cap, acceptance at the limit, and
  hostile inputs: forged declared sizes, traversal paths, duplicate basenames.
- **Auth** — timing-safe machine-token comparison, bare-vs-Bearer parsing,
  and email/password login that issues an HttpOnly session cookie through the
  auth bus.
- **Hermeticity** — the HTTP suites configure themselves entirely in-memory
  (loopback bus, in-memory consumers); a developer's `.env` or exported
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
  sidecar prints them. JetStream persistence is not wired yet.
