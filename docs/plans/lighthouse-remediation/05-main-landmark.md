# 05 — `<main>` landmark on login and article

**Size:** XS · **Depends on:** nothing

## Why
Lighthouse `landmark-one-main` failed on `/login` and `/articles/:slug`.

## Verify first
`apps/web/src/app/auth/login.page.ts` already has
`<main id="kb-main" class="login-shell">` and
`apps/web/src/app/reader/article.page.ts` already has a `<main>` element.
The accessibility thread likely landed these. **Re-run Lighthouse on both
routes before editing.**

## Work if still failing
1. Ensure exactly one `<main>` renders per route — the shell in
   `app.component.ts` plus a page-level `<main>` would produce two, which
   fails a different rule.
2. On `/articles/:slug`, confirm the `<main>` is present during the loading
   skeleton state too, not only after the article resolves. Lighthouse
   snapshots the settled DOM, but a skeleton-only render should still be
   landmarked.

## Acceptance
`landmark-one-main` passes on `/login` and `/articles/:slug`, and no route
renders more than one `<main>`.
