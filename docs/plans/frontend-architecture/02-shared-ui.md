# 02 — Shared UI primitives

**Size:** M · **Depends on:** 00 · **Blocks:** 03, 04

## Why
The same markup is copied by hand across pages: ~31 busy-button labels
keyed on untyped strings, 38 inline SVGs (one chevron path in 4 files, the
consent-checkbox SVG 6 times), an error notice in 4 pages, three names for
the article id across local interfaces, 24 tenant copy keys listed four
times in `control.page`, three identical role guards.

## Work
1. `shared/busy-button.component.ts`: `<button kb-busy-button [busy] key
   idle active>` renders label + disabled state from the page's `busy`
   signal. Migrate every `busy() === "x" ? "…ing" : "…"` site.
2. `shared/icon.component.ts`: `<kb-icon name>` with an inline sprite for
   chevron, check, close, search, bell, star, print, moon/sun stays local
   (animated). Replace the duplicated paths.
3. `kb-status kind="error"` with optional dismiss output; replace the four
   `<p class="notice" role="alert">` copies.
4. `models.ts`: `ArticleRef`, `PublishedArticle`, `ReviewQueueItem`,
   `ReviewDetail`, `FeedbackItem`, `ArticleRequest`, `Profile`; delete the
   component-local copies.
5. `tenant.ts`: export `COPY_KEYS` / `FLAG_KEYS`; `control.page` derives its
   overlay type and save payload from them.
6. `auth.guards.ts`: `requireRole(check, need)` factory.
7. `control.page`: use `runExclusive` for `save` and `uploadLogo`.

## Acceptance
- No `busy() ===` ternaries in templates.
- No duplicated SVG path strings across files.
- `grep -rn "^interface\|^export interface" src/app --include=*.page.ts
  --include=*.component.ts` returns only view-only shapes.

## Status
Done.
- `shared/busy-button.component.ts` (`button[kbBusyButton]`), `shared/icon.component.ts`
  (`kb-icon`: chevron, chevron-down, back, check, close, search),
  `shared/checkbox.component.ts` (`label[kbCheckbox]`), `kb-status kind="error"`.
- `models.ts` now owns `ArticleRef`, `PublishedArticle`, `ReviewQueue*`,
  `ReviewDetail`, `FeedbackItem`, `ArticleRequest`, `Profile`;
  `tenant.ts` owns `COPY_KEYS`, `FLAG_KEYS`, `AppearanceOverlay`, `AppearanceEditor`.
- Guards derive from one `requireSession()` factory.
- Left alone on purpose: the animated one-off SVGs (bell, theme toggle,
  article actions, lock/seek on the error page), the two glyphs inside the
  assistant widget (out of scope), and the "Uploading photo…" hint on
  Settings, which is a paragraph, not a button.
