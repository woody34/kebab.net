# 06 — Walkthrough play button accessible name

**Size:** XS · **Depends on:** nothing

## Why
`label-content-name-mismatch` fails on `/articles/:slug`. The button
`article.markdown > section.walkthrough > div.player > button.player-cover`
carries `aria-label="Play walkthrough"` while its visible text reads
**"Watch the walkthrough"**. Voice-control users who say what they see cannot
activate it.

## File
`apps/web/src/app/markdown/article-body.component.ts`, around line 48.

## Work
Make the accessible name contain the visible string. Two acceptable shapes:

- Drop `aria-label` entirely and let the button's own content name it. The
  `player-mark` span (tenant logo text) and the `player-hint` copy would then
  both contribute, which reads long but is honest.
- Keep an explicit label but start it with the visible text, e.g.
  `aria-label="Watch the walkthrough"`, and mark `player-mark` and
  `player-hint` `aria-hidden` so the name stays tight.

Prefer the second. The `<svg>` is already `aria-hidden`.

## Watch out
`videoLabel(block.caption)` on the `<video>` element is separate and unaffected.

## Acceptance
`label-content-name-mismatch` passes on `/articles/:slug`, and the button's
computed name begins with the words a user can see.
