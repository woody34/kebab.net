# 01 — Choose an image processing library

**Size:** S · **Blocks:** 02, 03, 09 · **Decision needed**

## Why
The solution has no image library today. `src/Kebab.Api` references only
`System.IdentityModel.Tokens.Jwt`; `Kebab.Infrastructure.Assets` stores opaque
bytes and never decodes them. Everything else in the image epic depends on
this choice.

## Target
.NET 10 (`global.json` pins SDK `10.0.400`). Runs in Linux containers per
`docker-compose.yml`.

## Candidates

| | Licence | Native deps | Formats out | Notes |
|---|---|---|---|---|
| **SixLabors.ImageSharp** | Six Labors Split Licence — free for open source and for companies under a revenue threshold; **paid above it** | none, fully managed | JPEG, PNG, WebP, GIF, TGA, BMP, PBM | Nicest API, best fit for a managed pipeline. Licence must be checked against this product's commercial status. |
| **Magick.NET** | Apache 2.0 | bundled native ImageMagick, large | everything, incl. AVIF | Heaviest, most capable. Container image grows notably. |
| **SkiaSharp** | MIT | native Skia, moderate | JPEG, PNG, WebP | Fast, no AVIF encode. Good middle ground. |

## Decision to make
1. Is this product commercial and above ImageSharp's revenue threshold?
2. Do we need **AVIF** output, or is **WebP** sufficient? WebP alone covers
   the whole modern browser matrix and keeps SkiaSharp viable. AVIF buys
   roughly another 20–30% at meaningfully higher CPU cost.

## Recommendation
**SkiaSharp + WebP** unless AVIF is a requirement or the ImageSharp licence is
clearly free for this product, in which case prefer **ImageSharp** for the
better API and zero native dependencies.

## Work
1. Confirm the licence position with whoever owns it.
2. Add the package to a new `Kebab.Infrastructure.Images` project rather than
   to `Kebab.Api`, keeping the codec dependency behind a port in
   `Kebab.Domain/Ports` as the existing `IAssetStore` is.
3. Record the decision and its reasoning in this file.

## Acceptance
Library chosen, licence position written down, port interface defined.
