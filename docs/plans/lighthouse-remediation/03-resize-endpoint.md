# 03 — Dynamic resize and re-encode endpoint

**Size:** L · **Depends on:** 01 · **Blocks:** 09, 10

## Why
Four screenshots on `/articles/access-the-knowledge-base` total roughly 13 MB
and are each about 3 MB while displayed at 720 px wide. Lighthouse estimates
12,975 KiB of savings. That single page weighs 16.4 MB against roughly 3 MB
for every other route.

## Existing surface to extend
`src/Kebab.Api/AssetServing.cs` maps `GET /assets/{**key}`. It is deliberately
unauthenticated because `<img>` cannot send the session bearer; keys are
unguessable and `AssetKeys.IsPathSafe` refuses traversal. Content types come
from the ingest allowlist. Keep all of that.

## Design
Add query parameters to the existing route rather than a parallel route, so
existing stored URLs keep working untouched:

```
/assets/<key>?w=720&f=auto&q=72
```

- `w` — target width. **Allowlist discrete values** (e.g. 360, 720, 1080,
  1440, 2160). Free-form widths turn the cache into an unbounded attack
  surface — anyone can request 10,000 distinct sizes.
- `f` — `auto` (negotiate from `Accept`), or an explicit `webp` / `jpeg` /
  `png`. `auto` must send `Vary: Accept`.
- `q` — optional quality, also clamped to an allowlist.
- No parameters returns the original bytes exactly as today.

## Rules
- Never upscale. If `w` exceeds the intrinsic width, serve the original.
- Preserve aspect ratio; no cropping in this iteration.
- Keep the SVG special case: `image/svg+xml` responses already get a
  sandboxing CSP header and must not be rasterised.
- Do not transform `profiles/` or `branding/` keys differently from others,
  but respect the existing mutable/immutable `Cache-Control` split in
  `AssetServing.IsMutableKey`.
- Emit a strong `ETag` derived from (asset bytes digest, width, format,
  quality) and honour `If-None-Match`.
- Bound decode work: reject absurd source dimensions and set a decode timeout,
  so a malicious upload cannot pin a core.

## Work
1. Parse and validate the query into a value type; reject unknown values with
   400 rather than silently ignoring them.
2. Wire the codec port from task 01.
3. Content negotiation for `f=auto` from the `Accept` header.
4. Cache headers, `ETag`, `Vary`.
5. Tests in `tests/Kebab.Api.Tests` for: no-params passthrough, allowlist
   rejection, no-upscale, format negotiation, `Vary`, conditional requests,
   SVG passthrough, traversal rejection still intact.

## Acceptance
A 3 MB PNG requested at `?w=720&f=auto` returns WebP well under 200 KB with
correct caching headers, and the unparameterised URL still returns the original.
