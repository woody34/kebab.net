# Lighthouse remediation plan

Source: Lighthouse 13.4.1 desktop audit of all 8 routes, run 2026-09-06 against
`ng serve` on `http://localhost:4200`. Scores were 70–73 performance,
94–100 accessibility, 96 best practices, 90–91 SEO.

## Scope decisions taken from feedback

| # | Finding | Decision |
|---|---|---|
| 1 | Article screenshots ~13 MB | Build a dynamic resize/re-encode API with a server cache. In scope. |
| 2 | Images missing width/height | In scope. |
| 3 | `aria-allowed-attr` on `/control` | **Out of scope** — owned by the parallel accessibility thread. |
| 4 | Heading order in review diff | In scope. |
| 5 | Missing `<main>` on `/login`, `/articles/:slug` | In scope. |
| 6 | Walkthrough play button name mismatch | In scope. |
| 7 | Missing meta description | In scope. |
| 8 | favicon 404, CSP meta warning, `_images` 404 | In scope. |

## Important caveat carried forward

The audit ran against the dev server. Unminified bundles, 2.9 MB of unbundled
Vite modules, and missing cache headers are `ng serve` artifacts and will not
appear in a production build. Task 00 establishes a production baseline so the
image work is measured against real numbers.

## Concurrency warning

A second thread is actively editing the accessibility surface. Files already
touched by it include `main.ts`, `login.page.ts`, `review-detail.page.ts`,
`article.page.ts`, `shared/title-strategy.ts`, and `errors/`. Tasks 04 and 05
below may already be resolved by that thread — verify before editing, and
rebase rather than overwrite.

## Status — all in-scope items delivered

Verified with `scripts/lighthouse-sweep.sh` against an isolated API and dev
server carrying real captured screenshots.

| Route | Perf | A11y | Best practices | SEO | Bytes |
|---|---|---|---|---|---|
| /login | 68 | 100 | 96 | 100 | 3,167 KiB |
| / | 68 | 100 | 100 | 100 | 3,262 KiB |
| /articles/:slug | 66 | 100 | 100 | 100 | 3,409 KiB |
| /reviews | 68 | 100 | 100 | 100 | 3,185 KiB |
| /reviews/:id | 68 | 100 | 100 | 100 | 3,359 KiB |
| /settings | 68 | 100 | 100 | 100 | 3,198 KiB |
| /control | 68 | 100 | 100 | 100 | 3,247 KiB |
| /feedback | 68 | 100 | 100 | 100 | 3,192 KiB |

Was 70–73 / 94–100 / 96 / 90–91, and the article page was 16,391 KiB.

Decisions taken, since none were answered before the work started:

1. **SkiaSharp, WebP output.** MIT, so no revenue threshold to track, and WebP
   covers the browser matrix. AVIF was not worth a second codec.
2. **Dimensions captured at ingest**, carried on the revision and returned by
   the article API. Excluded from the ingest fingerprint, so no existing
   article re-opens a review.
3. **Missing screenshots render as a labelled placeholder.** Stored bodies that
   already carry the broken form are recognised at render time, so no migration.
4. **Derivative cache is unbounded for now.** Keyed by source content digest in
   the existing asset store; eviction is the one piece of task 09 left open.

Still open, deliberately:

- `/login` logs a 401 from `GET /api/me`. That is the signed-out session probe
  behaving correctly; Lighthouse counts it as a console error. Silencing it
  means changing the endpoint to answer 200 with a null identity.
- `total-byte-weight` fails everywhere at roughly 3.1 MB. That is the dev
  server's unminified bundle, not the app: task 00's production baseline is the
  only way to see the real number.
- Derivative cache eviction (task 09).

## Task order

Phase 1 — baseline and quick wins (independent, small, parallelisable):

- [00-baseline.md](00-baseline.md)
- [04-heading-order.md](04-heading-order.md)
- [05-main-landmark.md](05-main-landmark.md)
- [06-play-button-name.md](06-play-button-name.md)
- [07-meta-description.md](07-meta-description.md)
- [08a-favicon.md](08a-favicon.md)
- [08b-csp-meta.md](08b-csp-meta.md)
- [08c-missing-images.md](08c-missing-images.md)

Phase 2 — image pipeline (sequenced, task 01 gates the rest):

- [01-image-library-decision.md](01-image-library-decision.md)
- [02-asset-dimensions.md](02-asset-dimensions.md)
- [03-resize-endpoint.md](03-resize-endpoint.md)
- [09-derivative-cache.md](09-derivative-cache.md)
- [10-responsive-markdown-images.md](10-responsive-markdown-images.md)
- [11-image-loading-treatment.md](11-image-loading-treatment.md)
- [12-preview-lightbox.md](12-preview-lightbox.md)
- [13-non-article-images.md](13-non-article-images.md)

Phase 3 — verification:

- [14-reaudit.md](14-reaudit.md)

## Open decisions needing your call

1. **Image library and licence** — see task 01. ImageSharp's licence is not
   free for commercial use above a revenue threshold; Magick.NET and SkiaSharp
   are the alternatives. This gates every other image task.
2. **Where intrinsic dimensions come from** — see task 02. Recommended:
   capture at ingest and expose per revision, rather than probing at render.
3. **What a missing screenshot should render as** — see task 08c. Options are
   drop the image, render a labelled placeholder, or fail the ingest.
