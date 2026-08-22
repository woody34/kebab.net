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

Backend: ASP.NET Core (`net8.0` and `net10.0`). Frontend: Angular 19,
standalone components and signals throughout.

See `docs/port/dotnet-angular-port-prompt.md` for the port specification this
tree was built against.

## Prerequisites

The solution multi-targets **.NET 8 and .NET 10** (`Directory.Build.props`),
so one build proves the code against both LTS runtimes.

- **Building requires the .NET 10 SDK.** An SDK can only target frameworks it
  shipped with or older, so the .NET 8 SDK fails restore with `NETSDK1045` the
  moment it sees the `net10.0` target. The .NET 10 SDK builds both.
- **Running the `net8.0` half of the test matrix requires the .NET 8 runtime**
  to be resolvable from the same dotnet root as the SDK (side-by-side install,
  as `dotnet-install` sets up in `~/.dotnet`). With only the .NET 10 runtime
  present, scope commands with `-f net10.0` — do **not** fall back to
  `DOTNET_ROLL_FORWARD`: the app itself runs fine that way, but the .NET 8
  in-proc test host predates `PipeWriter.UnflushedBytes`, which .NET 10's
  `System.Text.Json` requires, so every `WebApplicationFactory` response 500s.
  That mismatch is why the API test project pins its `Mvc.Testing` package per
  target framework.
- **Node 20+ and npm** for the Angular frontend.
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
  Kebab.Infrastructure.*  adapters behind the Domain ports: Memory, Mongo,
                          Assets (in-memory / filesystem), Auth (static / JWT)
  Kebab.Api               composition root, the two controllers (machine and
                          human surfaces), tenant identity
web/                      Angular reader, review, and account surfaces
tests/                    domain, contract, application, and HTTP suites —
                          each runs on both target frameworks
```

Persistence documents, domain records, and API DTOs are separate types —
Mongo shapes never leak into the domain, and the domain never serializes
itself.

## Tasks

```bash
moon run kebab:build        # dotnet build kebab.sln  (both TFMs)
moon run kebab:test         # dotnet test kebab.sln   (each suite × net8.0 + net10.0)
moon run kebab:format       # dotnet format --verify-no-changes
moon run kebab:lint         # eslint web/src --max-warnings=0
moon run kebab:web-test     # node --test  (markdown pipeline)
moon run kebab:web-format   # prettier --check web/src
moon run kebab:web-build    # ng build
moon run kebab:run          # dotnet run --project src/Kebab.Api -f net10.0
```

## Run locally

```bash
cp .env.example .env
dotnet run --project src/Kebab.Api --framework net10.0
```

The API listens on `http://127.0.0.1:3000` (`ASPNETCORE_URLS` in
`.env.example`; the checked-in launch profile matches). Machine tokens,
accepted bare or as `Bearer <token>`:

- ingest / verification: `KEBAB_INGEST_TOKEN` (`dev-ingest-token` in the
  example file)
- publish: `KEBAB_PUBLISH_TOKEN` (`dev-publish-token`) — the ingest token
  deliberately does not authorize publish

With either token unset, its routes return **503**, distinguishing "not
configured" from "bad credentials".

Human sessions come from `KEBAB_AUTH`:

- `static` — `KEBAB_DEV_TOKENS` maps bearer tokens to sessions. The bundled
  `dev-reader` / `dev-reviewer` / `dev-admin` map applies **only in the
  Development environment**; anywhere else, static auth without an explicit
  `KEBAB_DEV_TOKENS` fails startup rather than accepting well-known tokens.
- `jwt` — HS256 against `KEBAB_JWT_SECRET`; roles read from
  `KEBAB_JWT_ROLES_CLAIM` (default `roles`). When `KEBAB_JWT_ROLE_MAP` is
  configured it is exhaustive: claim values it does not name grant nothing, so
  an IdP that emits roles for other applications in the same claim cannot
  accidentally mint an admin.

## Frontend development

The reader is a client-rendered Angular app served as a static bundle. Run the
two halves side by side:

```bash
dotnet run --project src/Kebab.Api --framework net10.0
cd web && npm install && npm start
```

**Open <http://localhost:4200> — the client, not the API.** `npm start` runs
`ng serve` with a proxy (`proxy.conf.json`) that forwards `/api`,
`/config.json`, and `/assets` to the API on :3000. Sign in on **Account →
Session** by pasting one of the dev tokens; there is no anonymous surface, and
a signed-out visit says exactly where to go. The session token is the only
thing kept in local storage besides the theme choice (`kebab.theme`), which is
per-device and survives signing out.

Routes are lazy standalone components: `/` (published listing, category rail,
search hero, ⌘K palette with request-an-article on zero results),
`/articles/{slug}` (blocks, staleness badge, save / follow / print,
helpfulness with reasons, feedback, version history), `/reviews` and
`/reviews/{articleId}` (queue, side-by-side proposed/published, verdicts,
assignees, audit timeline — the nav link appears only for sessions whose
roles allow it), `/account` (session, theme, profile with byline consent,
inbox; admins also get feedback and article-request triage with in-place
redaction).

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

Screenshots and video land in the asset store: in-memory by default,
filesystem when `KEBAB_ASSET_DIR` is set. They are served from
`/assets/{key}` with content types inferred from the extension. The route is
deliberately unauthenticated — sessions are bearer tokens, and a browser
cannot attach an `Authorization` header to an `<img>` request — so asset URLs
are unguessable-by-construction (`{slug}/{revisionId}/{filename}`) rather
than gated. The filesystem store resolves every key against its root and
refuses anything that would escape it.

## Events

Every committed domain fact publishes one event — nine types, validated
against `src/Kebab.Application/Events/kebab-events.v1.schema.json` — after
the write lands, never before. This port ships an in-process publisher (a
capped ring buffer, used by the tests to assert ordering and payloads) rather
than a broker integration: the event *contract* is the deliverable, the
transport is a port with one implementation. Wiring a real broker means
implementing `IEventPublisher` and registering it in `Program`.

## Tests

```bash
dotnet test kebab.sln     # every suite, on net8.0 and net10.0
cd web && npm test        # markdown pipeline, in Node's test runner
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
- **Repository conformance** — the in-memory and Mongo adapters proven
  behaviorally identical (round-trips, listing order, miss paths) against a
  real ephemeral `mongod`, so "tests pass in memory mode" cannot hide a Mongo
  divergence. The two asset stores get the same treatment.
- **Zip safety** — refusal above every cap, acceptance at the limit, and
  hostile inputs: forged declared sizes, traversal paths, duplicate basenames.
- **Auth** — timing-safe machine-token comparison, bare-vs-Bearer parsing,
  and real HS256 tokens through the JWT verifier (wrong secret, expiry,
  missing subject, role-map exhaustiveness).
- **Hermeticity** — the HTTP suites configure themselves entirely in-memory;
  a developer's `.env` or exported variables cannot change their outcome.

## Quality gate

All of it must exit clean:

```bash
dotnet build kebab.sln                        # warnings are errors, analyzers on
dotnet test kebab.sln                         # both target frameworks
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
- Events are in-process only (see above); at-least-once delivery to external
  consumers is the Rust reference's NATS integration, not ported.
- `KEBAB_TENANT_FILE` (a single JSON file for tenant identity) is not ported;
  the individual variables cover the same surface.
