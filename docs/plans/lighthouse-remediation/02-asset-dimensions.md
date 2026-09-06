# 02 — Capture and expose intrinsic image dimensions

**Size:** M · **Depends on:** 01 · **Blocks:** 10, 11 · **Decision needed**

## Why
Feedback item 2 asks for width/height on images. Markdown images are generated
server-side as raw HTML strings in `apps/web/src/app/markdown/safe-markdown.ts`:

```js
return `<img alt="${attr(unescapeMarkdown(alt))}" src="${attr(safe)}" />`;
```

The client has no idea how large the file is until it decodes. Setting
`width`/`height` — the thing that actually prevents layout shift — therefore
requires the dimensions to travel with the content.

## Options

- **A. Capture at ingest.** Decode each asset once in `IngestService.ComposeRevision`,
  store `width`/`height` alongside `AssetKeys` on the revision, and return them
  from the article API. One decode per asset, ever. **Recommended.**
- **B. Probe on read.** Have the resize endpoint report dimensions and let the
  client fetch a manifest per article. Extra round trip, more moving parts.
- **C. Emit dimensions into the markdown.** Extend the image syntax the builder
  writes. Keeps everything in the body but bakes presentation into stored data
  and complicates the diff comparison in `review-comparison.ts`.

## Work for option A
1. Define the port method (e.g. `IImageProbe.Measure(bytes)`) in
   `Kebab.Domain/Ports`, implemented by the library chosen in task 01.
2. Extend the revision record in `Kebab.Domain/Records` with per-asset
   dimensions. `ArticleRevision.AssetKeys` is the natural neighbour.
3. Populate it in `IngestService.ComposeRevision`.
4. Expose it on the article response so `articles.ts` can carry it to the
   renderer.
5. **Check the fingerprint.** `StoredFingerprint` and `IncomingFingerprint` in
   `IngestService` must stay in agreement, or every existing article will look
   changed and open a spurious review. Either exclude dimensions from the
   fingerprint or add them to both sides.
6. Backfill: existing revisions have no dimensions. Decide between a migration
   pass and a graceful "no dimensions known" render path.

## Acceptance
Article API returns intrinsic width and height for every stored image asset;
the ingest fingerprint is unchanged for content that has not changed.
