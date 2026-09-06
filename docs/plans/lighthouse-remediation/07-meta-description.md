# 07 — Meta description on every route

**Size:** S · **Depends on:** nothing

## Why
`meta-description` fails on all 8 routes, costing one SEO point each. There is
no `<meta name="description">` in `apps/web/src/index.html` and nothing sets
one per route.

## Context
The app already solves the equivalent problem for titles:
`apps/web/src/app/shared/title-strategy.ts` provides a `KebabTitleStrategy`
wired in `main.ts`, and detail pages call `setPageTitle` once their record
loads. Mirror that shape rather than inventing a second mechanism.

## Work
1. Add a sensible default `<meta name="description">` to `index.html` so the
   audit passes even before hydration.
2. Extend the title strategy (or add a sibling service using Angular's `Meta`)
   to set a per-route description from route `data`.
3. Give each route a description in `main.ts` alongside its existing `title`.
4. Let `/articles/:slug` overwrite the placeholder with the article's own
   overview once loaded, the same way it overwrites the title.

## Reality check
This app is behind auth, so the SEO value is close to zero — the description
mostly serves link unfurls and the Lighthouse score. Keep the implementation
proportionate; do not build a full metadata framework.

## Acceptance
`meta-description` passes on all 8 routes. SEO score reaches 100 on routes
where it was the only failure.
