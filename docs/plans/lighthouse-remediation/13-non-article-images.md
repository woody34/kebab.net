# 13 — Sizes for images outside the article body

**Size:** S · **Depends on:** 02

## Why
Feedback item 2 says set width and height "where necessary". Task 10 covers
markdown images. This task covers everything else, so a future audit of a
different route does not regress.

## Places to check
- `apps/web/src/app/shared/avatar.component.ts` — profile photos from
  `/api/me/profile/photo` and `profiles/` asset keys
- Tenant branding logo via `/api/control/logo` and `branding/` keys, used by
  `tenant.ts` and the control page
- `apps/web/src/app/account/control.page.ts` — logo upload preview
- Any inline `<svg>` icons: these need no dimensions but should be
  `aria-hidden` where decorative, which many already are

## Work
1. Audit each `<img>` in the app for explicit `width`/`height` or a CSS
   `aspect-ratio` that reserves the box.
2. Note that `profiles/` and `branding/` keys are **mutable** per
   `AssetServing.IsMutableKey` and serve `private, no-cache`. They can still
   use the resize endpoint but will not benefit from the derivative cache in
   the same way — decide whether to cache them at all.
3. Add `loading="lazy"` only below the fold; avatars in the header are
   above it.

## Acceptance
No `<img>` in the app renders without a reserved box.
