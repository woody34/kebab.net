# 08c — `/_images/...` 404s on the review page

**Size:** M · **Depends on:** nothing · **Decision needed**

## Symptom
`/reviews/d4ba9c2e-...` logs two 404s:

```
/_images/add-a-comments-field-to-a-log-template/01-template.png
/_images/add-a-comments-field-to-a-log-template/02-add-field.png
```

## Root cause
`src/Kebab.Contract/ArticleBodyBuilder.cs` resolves media through
`AssetResolver.Url`:

```csharp
assetUrls.TryGetValue(filename, out var overrideUrl)
    ? overrideUrl
    : $"{basePath}/{slugSegment}/{EncodeUriComponent(filename)}";
```

`basePath` defaults to the literal `"./_images"`. In
`src/Kebab.Application/Ingest/IngestService.cs`, `ComposeRevision` only adds a
filename to `urls` when the ingest request actually carried the bytes:

```csharp
if (!request.Assets.TryGetValue(filename, out var bytes)) { continue; }
```

So a **bare JSON ingest** — steps that reference screenshots without uploading
them — bakes an unresolvable `./_images/<slug>/<file>` URL into the stored
revision body. With `<base href="/">` the browser resolves that to
`/_images/...`, which no route serves. The article in review was ingested this
way; the failure is baked into stored data, not a rendering bug.

## Decision needed
Pick one:

- **A. Omit the image.** Skip the markdown image node entirely when no asset
  was stored. Cleanest output, but silently loses the author's intent and the
  alt text.
- **B. Render a labelled placeholder.** Emit a marker the renderer turns into
  a "screenshot not supplied" glass card carrying the alt text. Keeps the
  review honest about what is missing. **Recommended.**
- **C. Reject the ingest.** Fail with `unresolved` media rather than storing a
  broken body. Strictest, but breaks the existing bare-JSON ingest path that
  `IngestService` deliberately supports (it fingerprints such revisions as
  no-media on purpose).

## Work once decided
1. Implement the chosen behaviour in `ArticleBodyBuilder` / `IngestService`.
2. Decide what to do about **already-stored** revisions carrying `_images`
   URLs — a migration, a render-time fallback, or leave them.
3. Add coverage in `tests/Kebab.Contract.Tests` for a revision whose media has
   no stored bytes.

## Acceptance
No `/_images/` requests leave the browser on any route; the review page shows
a deliberate state rather than a broken image.
