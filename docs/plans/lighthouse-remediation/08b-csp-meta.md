# 08b — Content Security Policy delivered twice

**Size:** XS · **Depends on:** nothing

## Why
Every route logs: *"The Content Security Policy directive 'frame-ancestors' is
ignored when delivered via a `<meta>` element."* `frame-ancestors` is
header-only by spec.

## Context
The policy is already sent correctly as an HTTP header by
`src/Kebab.Api/SecurityHeaders.cs`, which also sets `X-Frame-Options: DENY`.
The duplicate lives in `apps/web/src/index.html` as a `<meta http-equiv>` tag.
The meta tag is not redundant in development: `ng serve` serves `index.html`
from Vite, so the API's header never applies there.

## Work
1. Remove **only** the `frame-ancestors 'none';` directive from the `<meta>`
   tag in `index.html`. Keep the rest of the meta policy for dev-time cover.
2. Reconcile the two policies — they have drifted. The header allows
   `https://fonts.googleapis.com` and `https://fonts.gstatic.com`; the meta
   does not. The meta allows `http://127.0.0.1:3000`, `http://localhost:3000`,
   `ws:` and `wss:` in `connect-src`; the header does not.
3. Decide whether the dev-only origins belong in a build-time-substituted
   value rather than shipping to production.

## Watch out
Tightening `connect-src` in the meta could break the Vite HMR socket. Verify
`ng serve` still hot-reloads after the change.

## Acceptance
No CSP console warning on any route; framing is still denied in production;
dev server still works.
