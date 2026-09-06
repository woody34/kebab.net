# 08a — Favicon

**Size:** XS · **Depends on:** nothing

## Why
`GET /favicon.ico` returns 404 on every route, which is the console error
Lighthouse reports app-wide.

## Context
`apps/web/angular.json` already declares `"assets": [{ "glob": "**/*", "input": "public" }]`
but **`apps/web/public/` does not exist**. Creating it is enough to get files
copied into `dist/kebab-web/browser`, which the `CopyAngularSpa` MSBuild target
then copies into `src/Kebab.Api/wwwroot`.

## Work
1. Create `apps/web/public/`.
2. Add `favicon.ico` plus a modern `icon.svg`, and reference them from
   `index.html` with `<link rel="icon">`.
3. Decide whether the icon should follow tenant branding. `TenantStore` already
   serves a logo via `/api/control/logo`, so a per-tenant favicon is possible
   but is a larger change — recommend a static app icon for now.
4. Confirm the API serves `/favicon.ico` from `wwwroot` in production and that
   the dev server serves it from `public/`.

## Acceptance
No 404 for `favicon.ico` in the Lighthouse console-errors audit on any route.
