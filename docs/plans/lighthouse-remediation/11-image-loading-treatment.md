# 11 — Glass-morphism loading treatment for images

**Size:** M · **Depends on:** 10

## Why
Feedback item 1 asks that images have a solid loading strategy matching the
glass-morphism design, not a blank gap that snaps to content.

## Existing idiom to match
`apps/web/src/styles.css` already defines the vocabulary:

- `--glass2` token, `.glass` / `.glass2` / `.flat` surface classes
- `@keyframes kb-shimmer`, used by `.skeleton-line`, `.skeleton-row`,
  `.skeleton-stack`
- `@keyframes kb-fade`, `kb-fade-out`, `kb-pop-out`
- `apps/web/src/app/shared/article-skeleton.component.ts` uses `.skel`,
  `.skel-img`, `.skel-p`, and marks the whole block
  `role="status" aria-live="polite" aria-busy="true"`

Reuse these. Do not introduce a third shimmer.

## Work
1. Reserve the box from the `width`/`height` of task 10, so the placeholder is
   exactly the size of the final image.
2. Render a glass panel with the existing shimmer inside that box until the
   image decodes; fade the image in on `decode()` or the `load` event.
3. Respect `prefers-reduced-motion` — no shimmer, no fade, just the settled
   state. Check whether the existing keyframes already do this and follow suit.
4. Design an error state for an image that fails to load. There is precedent:
   `article-body.component.ts` renders `mediaFailed()` as a
   `.player-cover.static` panel with an `.error` paragraph.
5. Keep it CSS-first. An Angular component wrapper around every markdown image
   would mean restructuring the `[innerHTML]` render path — decide explicitly
   whether that cost is worth it, or whether a directive on the container
   plus CSS gets there.

## Open question
The markdown body is injected as raw HTML, so per-image Angular state is
awkward. Cheapest path is a container-level directive that listens for `load`
and `error` events (both bubble in the capture phase) and toggles classes.
Worth confirming before building.

## Acceptance
Images load into a reserved, on-brand placeholder; no layout shift; reduced
motion honoured; failures show a deliberate state.
