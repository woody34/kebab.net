# 12 — Click-to-preview at full resolution

**Size:** M · **Depends on:** 10, 11

## Why
Feedback item 1: the page should serve a small derivative inline and only
fetch the large original when the reader opens the preview.

## Prior art in the repo
`review-detail.page.ts` and `control.page.ts` already contain preview-ish UI —
read them before designing, so this does not become a third pattern. The
search modal (`search/search-modal.component.ts` plus `search-overlay.ts`)
is the closest existing overlay with focus management, and is the model to
follow.

## Work
1. Make article images activatable. An `<img>` inside a `<button>` or a
   `role="button"` container — decide which survives the `[innerHTML]` path.
2. On activation, open an overlay that requests the original (or the largest
   allowlisted width) and shows the inline derivative underneath, upscaled and
   blurred, until the full image decodes.
3. Overlay behaviour: focus trap, Escape to close, focus returned to the
   originating image, `aria-modal`, labelled by the image's alt text.
4. Reuse the glass overlay styling and `kb-fade` / `kb-pop-out` animations.
5. Do not preload the original on hover — that defeats the point.

## Watch out
`ViewTransitions` is wired in `main.ts` via `withViewTransitions`. A
view-transition name on the image would give a nice zoom, but check it does
not conflict with the router's transition on navigate.

## Acceptance
Inline images fetch only the small derivative; the original is requested only
after the reader opens the preview; the overlay is keyboard-operable and
returns focus.
