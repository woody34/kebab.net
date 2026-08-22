# Build "kebab": a white-label living-documentation knowledge base (.NET + Angular)

You are building a product from scratch. This document is the complete
specification. It describes a system that exists and works in another stack;
your job is to build the same system in **.NET (backend) and Angular
(frontend)**. Where this document states a contract — field names, validation
messages, status codes, byte-level output — reproduce it exactly. Where it
describes behavior, reproduce the behavior.

---

## 1. What the product is

A **living-documentation knowledge base**. Customer-facing how-to articles are
not written by hand: they are *generated from deterministic end-to-end test
runs*. A test drives the real product, capturing a screenshot per step, a
narrated walkthrough video, and any notifications the workflow emitted. That
capture is posted to this system, which turns it into an article, routes it
through a GitHub-pull-request-style review, and publishes it to readers.

The payoff: **freshness you don't have to trust, because it's tested.** An
article goes stale the moment its generating test fails — not on a calendar.

It is **white-label**: one build serves any tenant. Branding, palette, and
domain registries come from runtime configuration, never from code.

### Core nouns

- **Article** — an aggregate identified by a slug. Owns revisions and an
  append-only audit trail. Never deleted.
- **Revision** — one ingested capture: generated Markdown body, snapshot
  metadata, asset keys, status. Never mutated after creation, never deleted.
- **Review** — a pull-request-like aggregate over an article. Each ingest is a
  "commit". Publishing is the "merge". Its state is *derived*, never stored.
- **Verification** — a CI-reported pass/fail per slug. Drives staleness.

---

## 2. The ingest contract — reproduce exactly

This is a machine-to-machine contract with an existing producer. Field names,
validation messages, caps, and status codes are **fixed**. A client that works
against the reference implementation must work against yours unchanged.

### 2.1 Endpoints

| Method | Path | Auth | Body | Success |
|---|---|---|---|---|
| POST | `/api/ingest` | ingest token | `application/json` (bare manifest), `application/zip`, `application/x-zip-compressed`, or `multipart/form-data` (first file part) | 201 if a new article, else 200 |
| POST | `/api/publish` | **separate** publish token | `{articleId, revisionId}` | 200 |
| POST | `/api/verification` | ingest token | verification report | 200 |
| GET | `/api/health` | none | — | 200 `{"status":"ok"}` |

**Token rules.** Accepted either bare or as `Bearer <token>`. Compared in
**constant time** — a length or prefix difference must not be observable in
response timing. An unconfigured token means the endpoint returns **503**, not
401. The ingest token must not authorize publish, and vice versa.
`application/octet-stream` is **not** treated as a zip.

### 2.2 Resource caps

```
request body           100 MiB
zip entries            512
zip entry (declared)   64 MiB
zip total              256 MiB   (checked against declared sizes AND actual inflated bytes)
verification body      5 MiB
```

A declared size over the cap must be refused **before inflating** — this is the
zip-bomb guard. Cap violations return **413**.

### 2.3 Zip handling — security critical

- Entries are keyed by **basename only**. `../../etc/passwd.png` collapses to
  `passwd.png`. This is the path-traversal guard.
- A duplicate basename is a **400**, never a silent overwrite.
- `steps.json` is located by basename anywhere in the archive, at any depth.

### 2.4 The manifest (`steps.json`)

```jsonc
{
  "title": "string",
  "audience": "string",            // e.g. "Facility staff"
  "slug": "string",                // path-safe; also the asset folder
  "category": "string",
  "featureFlag": "string?",        // path-safe
  "tags": ["string"]?,             // path-safe, unique
  "version": "string",             // authored; NEVER rendered into the body
  "lastReviewed": "2026-06-25",    // ISO date; NEVER rendered into the body
  "overview": "string",
  "prerequisites": ["string"]?,
  "complianceNote": "string?",
  "whatsNext": "string?",
  "sourceRunId": "string?",
  "relatedSlugs": ["string"]?,     // no duplicates, no self-reference; targets need not exist
  "video": { /* see below */ }?,
  "standards": [ /* citations */ ]?,
  "steps": [ /* non-empty */ ]
}
```

**Step:**
```jsonc
{
  "id": "string?",                 // path-safe, unique within the article
  "label": "string",
  "screenshotFilename": "string",  // path-safe
  "caption": "string?",
  "narration": "string?",
  "complianceNote": "string?",
  "startMs": 0,                    // finite, >= 0 — becomes a video chapter
  "notifications": [ /* see below */ ]?,
  "standards": [ /* citations */ ]?
}
```

**Notification:**
```jsonc
{
  "channel": "email" | "sms" | "slack",
  "templateId": "string?",         // REQUIRED for email; must exist in the notification registry
  "subject": "string?",
  "recipientRole": "string",       // must NOT contain "@"
  "payloadFilename": "string"      // path-safe, unique ACROSS THE WHOLE ARTICLE
}
```

**Standards citation:**
```jsonc
{
  "ref": "programId:provisionId",  // must resolve in the standards registry
  "claim": "supports" | "enables" | "provides-evidence-for",
  "note": "string?"
}
```
Note the claim vocabulary deliberately excludes "complies-with" — a documentation
system must not assert legal compliance.

**Video:**
```jsonc
{
  "filename": "string",            // path-safe
  "caption": "string?",
  "narrated": true,
  "captionsFilename": "string?",   // must end .vtt when narrated
  "captionsLanguage": "en-US",     // BCP-47
  "captionsLabel": "string?",
  "provenance": {
    "adapterVersion": "...", "argoVersion": "...",
    "ttsEngine": "...", "ttsModel": "...",
    "ttsModelRevision": "40-char lowercase hex?",
    "voice": "...",
    "sourceFilename": "path-safe",
    "sourceSha256": "64-char lowercase hex"
  }?
}
```

### 2.5 Validation rules

- **Path-safe** means every character is ASCII alphanumeric, `.`, `_`, or `-`.
- Standards `ref` grammar: `^[a-z0-9-]+:[A-Za-z0-9.()-]+$`.
- Captions language: `^[A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$`.
- `ttsModelRevision`: `^[a-f0-9]{40}$`; `sourceSha256`: `^[a-f0-9]{64}$`.
- Step `id` unique within the article; `payloadFilename` unique across **all** steps.
- Email notifications require a `templateId` present in the registry. This is a
  deliberate tripwire: when a workflow starts sending something new, ingest fails
  loudly rather than documenting an unknown message.
- **Narrated-video invariants.** If any narration metadata is present,
  `video.narrated` must be `true`. If `narrated` is true then `captionsFilename`
  (`.vtt`), `captionsLanguage`, `captionsLabel` and a complete `provenance` are
  all required, **and every step must carry non-empty `narration` and a numeric
  `startMs`**.
- **Absent vs null matters.** A missing key means "not provided". An explicit
  `null` is present-and-wrong, and must be rejected. Validate over the parsed
  JSON tree, not over a deserialized object that erases the distinction.

**Error reporting.** Validation stops at the **first offender** and returns
**400** with `{"error": "<message>"}`. Message format:

```
Field "steps[2].label" must be a non-empty string
```

Reproduce this format — index notation, quoted field path, and all.

### 2.6 Ingest response

```jsonc
{
  "articleId": "...", "slug": "...", "revisionId": "...",
  "created": bool,      // brand-new article  -> HTTP 201
  "deduped": bool,      // replayed sourceRunId against a still-in-review revision
  "noChange": bool,     // re-capture identical to the open head or the published revision
  "unresolvedRelatedSlugs": ["..."]   // advisory only; never fatal
}
```

Status codes: **201** created, **200** otherwise, **400** malformed or missing
assets, **401** bad token, **409** slug conflict, **413** too large, **503**
token unconfigured.

### 2.7 The ingest algorithm

1. Hash every posted asset (SHA-256).
2. Resolve `unresolvedRelatedSlugs` (advisory).
3. Look up the article by slug.
4. **Existing article:**
   a. If `sourceRunId` matches a revision **still in review**, return `deduped`.
   b. Build a draft and compare against the open review's head, then the
      published revision. If nothing material changed, return `noChange`.
      "Material" = the generated body with each asset URL replaced by that
      asset's content hash, plus the per-asset hash set, notification records,
      feature flag, tags, and related slugs.
   c. Allocate the revision id **before** building the body — asset URLs are
      revision-scoped.
   d. **Verify every referenced asset is present before writing anything** —
      screenshots, video, captions, notification payloads. Missing → 400 with
      nothing persisted.
   e. Upload media through the asset-store port. **Notification payload JSON is
      validated as present but never stored** — it may contain personal data.
   f. Build the body; supersede the previous head; append the revision (status
      In Review); open or advance the review.
5. **New article:** create the shell, then as above, with `created: true`.

Writes are attributed to a synthetic pipeline actor (e.g. uid `docs-pipeline`),
never to a human.

### 2.8 Verification report

```jsonc
{ "runId": "string?|null",                 // <= 512 chars
  "results": [ { "slug": "path-safe, <=512 chars",
                 "outcome": "passed" | "failed" | "skipped" } ] }  // 1..500
```
Latest-wins upsert keyed by slug. `reportedAt` is stamped by the **server**
clock, never accepted from the client. Response `{"recorded": n}`.

---

## 3. Markdown generation — byte-exact

The article body is generated deterministically. Two runs over the same input
must produce identical bytes. Sections are joined with `\n\n` and the document
ends with exactly one trailing newline.

Order:

1. `# {title}`
2. `**Audience:** {audience}` — note `version` and `lastReviewed` are **never** rendered
3. `---`
4. `## Overview` + overview
5. `## Walkthrough` + optional caption + a fenced ` ```clio-video ` block
6. `## Prerequisites` — bullet list
7. `## Steps` — per step: `### Step {n}: {label}`, optional caption,
   `![{escapedLabel}]({imageUrl})`, an optional `> **Compliance note:** …`
   blockquote (every line prefixed), one fenced ` ```clio-notification ` block
   per notification, then a fenced ` ```clio-standards ` block
8. `## Notifications` — roll-up table `| Step | Channel | Message | Recipient |`
   with channel labels `Email` / `Text message` / `Slack`
9. `## Compliance note` — blockquote
10. `## Compliance standards` — article-scoped standards fence + the registry's
    disclaimer in italics
11. `## What's next`

**Fenced descriptors.** The body carries **no raw HTML**. Rich elements ride as
fenced JSON blocks the renderer interprets:

- `clio-video`: keys in fixed order — `src`, `caption`, `download` (literal
  string `"Download the walkthrough"`), then `narrated` and
  `captions{src,language,label,default:true}` only when fully narrated, then
  `chapters:[{label,startSec}]` **only when at least one step has `startMs`**
  (the key is omitted entirely otherwise, so pre-feature output stays identical).
- `clio-notification`: `{channel, templateId?, subject?, recipientRole, ref}`
  where `ref` is the payload filename.
- `clio-standards`: `{scope: "step"|"article", citations:[{ref,claim,note?}]}`

**Escaping.** Image alt text escapes `\`, `[`, `]`. Table cells escape `|`.
Asset URL is a lookup in the provided map, falling back to
`{basePath}/{urlEncode(slug)}/{urlEncode(filename)}`.

**Number formatting is a real hazard.** `startSec` must serialize as `8`, not
`8.0` — match JavaScript's `JSON.stringify` numeric output. Fractional values
like `12.5` must survive.

Lock this with golden-file tests.

---

## 4. Domain model

### 4.1 Revision status machine

```
InReview   -> Approved | Rejected | Archived | Superseded
Approved   -> Published | InReview | Archived | Superseded
Published  -> Archived
Rejected   -> InReview | Archived | Superseded
Archived   -> (terminal)
Superseded -> (terminal)
```

Status lives on the **revision**. The article holds a `publishedRevisionId`
pointer: publishing moves it; archiving the live revision clears it. Invalid
transitions are refused with a domain error. Exactly one revision per article is
In Review at a time — a new ingest supersedes the prior head.

### 4.2 Audit trail

Every transition appends an entry: event label, revision id, from/to status,
actor uid and name, ISO-8601 timestamp. Labels are exactly:

```
Submitted For Review | Approved | Rejected | Published | Archived | Superseded
```

**Append-only.** Expose no operation that edits or deletes a revision or an
audit entry. This is a compliance surface.

### 4.3 Versioning

First publish is `1.0`. On re-publish, count `^### Step \d+:` matches in the
body: if the count differs from the outgoing live revision, bump major and reset
minor; otherwise bump minor.

### 4.4 Review state — derived, never stored

```
head Published                        -> Merged
head Rejected | Archived | Superseded -> Closed
head Approved                         -> Approved
head InReview + a blocking verdict    -> ChangesRequested
head InReview                         -> Open
```

Verdicts are `Approve`, `RequestChanges`, `Comment`. A verdict recorded against a
revision that has since been superseded is **stale** — it must not block the
current head.

### 4.5 Roles

Three roles: `Reader`, `Reviewer`, `Admin`. One table drives the gate:

- `InReview`, `Approved`, `Rejected` transitions → Reviewer or Admin
- `Published`, `Archived`, `Superseded` → **Admin only**
- Reading published content → any role

Derive the read gate from the write gate (e.g. "may see review surfaces" is
defined as "may drive a revision to Approved") so the two cannot drift apart.

---

## 5. Architecture — required

**Clean / hexagonal, with dependency inversion:**

- A **domain project** with entities and the state machine, depending on **no**
  framework — no ASP.NET, no MongoDB driver, no HTTP types. It also declares the
  **port interfaces**.
- **Infrastructure projects** implement those ports.
- **Use-case/service classes** receive ports via constructor injection as
  interfaces, registered in the DI container at the composition root.
- **Three distinct model layers with explicit mapping**: persistence documents,
  domain entities, and API DTOs are separate types. Never reuse one type across
  layers.

**Ports to define** (all async, all returning a result/typed error rather than
throwing for expected conditions):

```
IArticleRepository       FindBySlug, FindById, Create, Save,
                         FindPublished, FindByRevisionStatus
IReviewRepository        FindOpenByArticle, Save
IVerificationRepository  Record, FindBySlug
IAssetStore              Put(key, bytes, contentType) -> url, Get(key), UrlFor(key)
IAuthVerifier            Verify(bearer) -> Session
```

Semantics the ports must honor: `Create` reports a **slug conflict** distinctly
(it maps to HTTP 409 and is how a race between two first-ingests is resolved —
back it with a unique index); `Save` is a whole-aggregate replace; listing
methods return a **stable order**.

Provide **two implementations of each repository**: in-memory (tests, local dev)
and MongoDB (deployment), selected by configuration. Ship a **parity test suite**
proving both behave identically — this doubles as the conformance suite for
anyone writing a third-party adapter.

---

## 6. HTTP API

The four machine endpoints in §2, plus a human API behind session auth:

```
GET  /api/kb/articles                     any role   published list
GET  /api/kb/articles/{slug}              any role   published article + latest verification
GET  /api/reviews                         reviewer+  queue: open reviews, awaiting publish
GET  /api/reviews/{articleId}             reviewer+  detail: body, verdicts, audit timeline
POST /api/reviews/{articleId}/verdicts    reviewer+  {kind, comment?}
POST /api/articles/{articleId}/approve    reviewer+  {revisionId}
POST /api/articles/{articleId}/reject     reviewer+
POST /api/articles/{articleId}/resubmit   reviewer+
POST /api/articles/{articleId}/publish    admin
POST /api/articles/{articleId}/archive    admin
GET  /config.json                         none       tenant identity + theme palettes
```

Every error is `{"error": "<message>"}`. Role failures are **403**, bad
credentials **401**, illegal transitions **409**, unknown ids **404**.

**The identity rule, absolute:** every write is attributed to the **verified
session**, never to anything in a request body. There must be no code path that
reads an actor from a payload.

---

## 7. Authentication

Two independent systems.

**Machine** — shared bearer tokens for the pipeline routes (§2.1), constant-time
compared, separate tokens for ingest and publish.

**Human sessions** — behind the `IAuthVerifier` port, returning
`Session { uid, name, roles[] }`. Ship two implementations selected by config:

- **static tokens** — a JSON map of token → uid/name/roles, for dev and CI.
- **JWT** — HS256 against a configured secret, with a configurable claim path
  for roles and a configurable mapping from the provider's role names to the
  three domain roles. Names that map to nothing grant nothing.

Misconfiguration fails at **startup** (JWT selected with no secret, malformed
map), never as a server that silently refuses everyone.

Note the system only *verifies* tokens — it does not issue them. An identity
provider sits in front.

---

## 8. White-labeling

`GET /config.json` (unauthenticated) serves tenant identity: app title, logo
text, document-id prefix, support contact, and **two complete theme palettes**
(light and dark), each of ~25 named color tokens.

The frontend injects those as CSS custom properties. **Every color in the app
resolves through one of those properties** — no component may hard-code one. If
you use Tailwind, alias its color scale to the custom properties (Tailwind v4's
CSS-first `@theme` does this cleanly) so utilities compile to `var(--token)` and
a tenant restyles the same build with no rebuild.

**Merge rule:** a tenant names as few tokens as it likes; each unnamed token
keeps the bundled default for that mode. `/config.json` always returns both
palettes complete, so a half-written override can never leave text the color of
its background.

Two registries are also tenant data, loaded from files with bundled defaults:
the **notification template catalog** and the **standards registry** (programs,
provisions, and a legal disclaimer).

A pitfall worth stating: if your framework mounts the palette once at startup
but the config arrives asynchronously after first paint, the tenant's colors
will never apply. Make sure the palette is applied reactively.

---

## 9. Frontend (Angular)

A client-rendered SPA. Served as static files by the backend in production, with
a dev server proxying `/api`, `/config.json` and `/assets` to the backend.

### Surfaces

**Reader**
- **Knowledge base** — a dark hero band carrying the tenant wordmark, a heading,
  and a prominent search field (with a ⌘K affordance). Below it a two-column
  layout: a left sidebar of categories and their articles, and a main column
  listing articles grouped by category as compact single-line rows with a
  trailing chevron.
- **Article page** — breadcrumb, title, a meta row of chips (category, version,
  review date), reviewer byline with avatar, a collapsed "What changed in this
  release" disclosure, version history, prerequisites, the walkthrough player
  with clickable chapters and captions, numbered steps with screenshots,
  notification callouts, standards citations, and a helpfulness prompt.
  A **stale badge** whenever the latest verification outcome is `failed`.
- **Search modal** — keyboard-invoked; a zero-result search offers to request an
  article.

**Review**
- **Queue** — grouped as In review / Approved awaiting publish / Needs
  re-verification, each with a count; a "Publish all" action for admins.
- **Detail** — the proposed revision side-by-side against the published one,
  restrictable to changed sections; verdict controls (Approve / Request changes
  / Deny); a merge gate stating how many approvals remain, with an admin
  override that records the unmet reasons into the audit trail; assignees;
  version list; audit timeline.

**Account / admin** — profile (display name, title, credentials, bio, photo, and
a consent switch controlling whether the identity appears on bylines); theme
choice (light / dark / system); notification inbox; admin triage of reader
feedback and article requests, each item resolvable or **redactable**.

### Rendering rule

Article bodies are Markdown and **must never be rendered as raw HTML**. Parse
the Markdown, drop any inline-HTML nodes, and intercept the three fenced
descriptor languages (`clio-video`, `clio-notification`, `clio-standards`),
rendering each through a dedicated component: an HTML5 player with a caption
track and chapter buttons; a callout card; a citation list.

---

## 10. Additional records (build these too)

Beyond articles and reviews: **bookmarks** and **category subscriptions**
(soft-deleted, keyed `{uid}:{key}`), an in-app **notification inbox** (a row per
follower fanned out when an article in a followed category publishes),
**article feedback**, **article requests** (queued / in progress / fulfilled),
**user profiles**, an append-only **print/controlled-copy ledger**, and
**helpfulness votes**.

**Redaction** (privacy requirement): clearing user-entered text must happen
**in place**, leaving the record and its audit entry intact. Never delete.

---

## 11. Optional: event publication

The reference implementation includes an event stream so third parties can
project the data into their own stores in any language. Nine event types:

```
article.revision-ingested   article.submitted-for-review   article.approved
article.rejected            article.published              article.archived
article.superseded          review.verdict-recorded        verification.reported
```

A versioned envelope (`eventId`, `type`, `version`, `aggregateId`, `occurredAt`,
`actor`, `payload`) published as JSON Schema — the envelope, not your language's
types, is the third-party contract. Delivery is at-least-once, so consumers must
be idempotent on event id. Assets never travel on the bus: events carry a claim
check (key, sha256, content type).

Treat this as a later phase; note it now so the domain emits events at the right
seams rather than being retrofitted.

---

## 12. Quality bar

The reference implementation is ~20,000 lines with ~230 tests and holds these
gates on every change. Match the spirit with .NET/Angular equivalents:

- Zero compiler warnings; warnings-as-errors.
- Static analysis clean (.NET analyzers, ESLint) with **no suppressions** —
  findings are fixed by refactoring.
- Formatter clean (`dotnet format`, Prettier).
- Full test suite green.

**Testing strategy that matters most:**
1. **Golden-file tests** for Markdown generation — byte-for-byte.
2. **Per-rule validator tests**, each asserting the exact first-offender message.
3. **Integration tests** over the HTTP surface for every content type, every
   cap, the zip rules, dedup/no-op idempotency, and supersede.
4. **A full transition-matrix test** — every ordered pair of the six statuses,
   asserting exactly the legal set succeeds.
5. **Repository parity tests** — in-memory and MongoDB must be indistinguishable.
6. **Role-gate tests over HTTP** — reader, reviewer, and admin against every
   route.

**Naming.** Name methods, components, and tests after user-visible behavior, not
mechanism: `ProvisionProject` not `CreateProject`; a test reads "publishes a
revision and clears the pointer when it is archived", not "returns 200 on POST".

---

## 13. Build order

1. Domain project: entities, status machine, audit, versioning, review
   derivation, roles. Pure, no framework. Full transition-matrix tests.
2. Contract project: manifest validation and the Markdown generator, with
   golden files and per-rule tests. The registries as loadable data.
3. Ingest: `/api/ingest` end to end with the ports, in-memory + MongoDB
   adapters, and a local-filesystem asset store.
4. `/api/publish`, `/api/verification`, `/api/health`, then the session-gated
   reader and review API.
5. Angular reader surfaces, then review surfaces, then account/admin.
6. The additional records in §10, wired into the surfaces.

Ship each step behind its gates before starting the next.

---

## 14. Non-negotiables

- **Never change the ingest contract** — field names, validation messages,
  status codes, caps. An existing producer depends on it.
- **Never hard-code tenant identity** — names, colors, registries — outside
  configuration defaults.
- **Never reuse one type across persistence, domain, and API.**
- **Never mutate or delete a revision or an audit entry.**
- **Never store a value the domain can derive** (review state especially).
- **Never take an actor identity from a request body.**
- **Never render raw HTML from an article body.**
