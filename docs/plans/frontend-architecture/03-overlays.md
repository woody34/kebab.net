# 03 — Overlays

**Size:** M · **Depends on:** 02 · **Blocks:** nothing

## Why
Outside-click + Escape + `Presence` + focus restore is implemented in the
app shell popovers, the search modal, the assistant panel, `kb-select`, and
(without Escape or focus return) the review export menu. Only the search
modal traps focus; the assistant `role="dialog"` has no trap and no
`aria-modal`.

## Work
1. `shared/dismissable.directive.ts` (`kbDismissable`): takes a `Presence`,
   closes on outside pointerdown and Escape, restores focus to the opener.
2. `shared/focus-trap.directive.ts` (`kbFocusTrap`): traps Tab within the
   host, moves focus in on mount, returns it on destroy.
3. Migrate: app shell inbox + account popovers, search modal, assistant
   panel, `kb-select`, review-detail export menu. Delete the per-component
   `@HostListener` copies and the `trigger`/`setTimeout` focus code.
4. While there, convert remaining `@HostListener` to `host: {}`.

## Acceptance
- `grep -rn "@HostListener" src/app` returns nothing.
- `grep -rn "document.querySelector" src/app` returns only the skip link in
  the app shell, which reaches the routed page's `<main>` on purpose.
- Every overlay closes on Escape and returns focus to its opener.

## Status
Done. `shared/dismissable.directive.ts` and `shared/focus-trap.directive.ts`
back the app-shell popovers, the search modal, the assistant panel,
`kb-select`, and the review export menu. Verified in the browser against
the seeded API: focus moves in on open, Escape and outside pointer-down
close, focus returns to the trigger, and clicking the trigger while open
toggles instead of reopening. The assistant panel now has a focus trap
and returns focus to its bubble, which it did not before.
