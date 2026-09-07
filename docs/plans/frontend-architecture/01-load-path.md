# 01 — One load path

**Size:** M · **Depends on:** 00 · **Blocks:** 04

## Why
`CacheScope.load()` in `data-cache.ts` implements stale-while-revalidate
and has zero callers; six pages retype it with diverging error handling.
`ArticlesStore`, `ProfileStore`, `InboxStore`, `SessionStore` each open-code
a `++this.generation` guard; `ReviewDetailPage` and `AdminTriageComponent`
have none, so a late response can overwrite a newer page.

## Work
1. `shared/latest.ts`: a small `Latest` helper (`begin()` returns a token,
   `current(token)` tells whether it still wins). Replace the four
   hand-rolled counters.
2. Extend `CacheScope.load()` so it can report whether it painted from cache
   and let the caller decide on the loading flag; route `article.page`,
   `knowledge-base.page`, `review-detail.page`, `review-queue.page`,
   `control.page`, `admin-triage.component` through it.
3. Add the missing generation guard to review-detail and admin-triage via
   the helper.

## Acceptance
- `grep -rn "generation" src/app` finds only `shared/latest.ts`.
- `grep -rn "peek<" src/app` finds only `data-cache.ts` (admin-triage keeps one
  untyped `peek()` to decide whether its combined loading flag is needed).
- Navigating article A → B before A resolves never shows A.

## Status
Done. `shared/latest.ts` (with tests) replaces the four counters; all six
pages and the three list stores go through `CacheScope.load()`. Behaviour
change worth knowing: a page that already painted a cached copy now keeps it
when the refresh fails, instead of blanking (article page used to blank).
