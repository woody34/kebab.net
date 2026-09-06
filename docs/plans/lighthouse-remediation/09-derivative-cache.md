# 09 — Server-side derivative cache

**Size:** M · **Depends on:** 03

## Why
Re-encoding a 3 MB PNG on every request trades bandwidth for CPU. The endpoint
needs to decode once and serve the derivative from then on.

## Design
Reuse `IAssetStore` rather than inventing a second storage abstraction. Both
implementations already exist: `FileSystemAssetStore` and `InMemoryAssetStore`
in `src/Kebab.Infrastructure.Assets`.

Derivative key shape, kept inside the existing `AssetKeys.IsPathSafe` charset
(ASCII alphanumerics plus `.`, `_`, `-` per segment):

```
derived/<sha of source bytes>/<width>-<quality>-<format>.<ext>
```

Deriving the first segment from the **content digest**, not the source key,
means a re-ingest that changes the bytes naturally misses the cache, and an
unchanged re-ingest reuses it.

## Rules
- Cache is a pure function of (source bytes, width, format, quality). Nothing
  request-specific may enter the key.
- Single-flight: concurrent requests for the same derivative must decode once,
  not N times.
- Bound the store. Decide between an LRU with a size cap, a TTL sweep, or
  eviction tied to revision deletion. A cache that only grows will eventually
  fill the volume `FileSystemAssetStore` writes to.
- Derivatives are never served directly from `/assets/derived/...` — the
  `derived/` prefix should be refused on the public route so the cache cannot
  be enumerated.

## Work
1. Key derivation and the `derived/` route guard.
2. Read-through cache in the resize path.
3. Single-flight coordination.
4. Eviction policy — needs a decision on which of the three above.
5. Tests: cache hit path, miss path, concurrent single-flight, `derived/`
   refused on the public route.

## Acceptance
Second request for the same derivative does no decode work; the cache cannot
grow without bound; derivative keys are not publicly addressable.
