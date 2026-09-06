# 04 — Heading order in the review diff

**Size:** XS · **Depends on:** nothing

## Why
Lighthouse `heading-order` failed on `/reviews/:articleId`, pointing at
`div.diff-stack > section.diff-region > button.diff-region-head > h3`.

## Verify first
The current source of `apps/web/src/app/review/review-diff.component.ts`
already renders `<h2>{{ region.heading }}</h2>` inside `.diff-region-head`.
The parallel accessibility thread appears to have changed this after the
audit ran. **Re-run Lighthouse on this route before editing anything.**

## Work if still failing
1. Confirm the page's heading ladder from `<h1 class="review-page-title">`
   downwards has no skipped level.
2. The diff region headings sit alongside `<h2 class="group-label">Reviewers</h2>`
   and `<h2 class="group-label">Versions</h2>` — keep them at the same level.
3. Check both diff modes (`full` and region view) and both sides of the split.

## Acceptance
`heading-order` passes on `/reviews/:articleId`.
