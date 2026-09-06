# 10 — Responsive images in article markdown

**Size:** M · **Depends on:** 02, 03

## Why
Covers feedback items 1 (serve the right size) and 2 (width/height). Fixes
`unsized-images` on `/articles/:slug` and `/reviews/:articleId`, and most of
`image-delivery-insight`.

## Where
`apps/web/src/app/markdown/safe-markdown.ts`, line ~249, currently emits:

```js
return `<img alt="${attr(unescapeMarkdown(alt))}" src="${attr(safe)}" />`;
```

The result is injected with `[innerHTML]` from `article-body.component.ts`, so
whatever attributes are emitted must survive that path.

## Work
1. Emit `srcset` across the allowlisted widths from task 03, with a `sizes`
   value matching the article column. The audit measured a 720 px display
   width in a 1335 px viewport.
2. Emit `width` and `height` from the dimensions plumbed in task 02, so the
   browser reserves the box before bytes arrive.
3. Add `loading="lazy"` and `decoding="async"`. **Do not lazy-load the first
   image** if it is ever the LCP element — check against the audit, where LCP
   on the article page is currently a text node.
4. Keep the URL passing `safeUrl()`. Query strings on `/assets/...` must not
   be stripped by the sanitiser — verify against
   `apps/web/src/app/markdown/safe-markdown.test.ts`, which asserts
   `safeUrl("./_images/a/01.png")` and `safeUrl("/assets/walk.mp4")` are
   preserved.
5. Handle the no-dimensions case from task 02's backfill decision without
   emitting `width="0"`.

## Watch out
`review-comparison.ts` diffs rendered bodies. Changing the emitted HTML changes
diff output. Check `apps/web/src/app/review/review-comparison.test.ts`, which
asserts on `![Open](/assets/slug/rev-1/01.png)` markdown.

## Acceptance
`unsized-images` passes; article page total weight drops from 16.4 MB to the
low hundreds of KB; CLS stays at 0.
