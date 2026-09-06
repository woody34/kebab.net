using System.Security.Cryptography;
using Kebab.Application;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;

namespace Kebab.Api;

/// <summary>
/// Public media route. Remains unauthenticated because <c>&lt;img&gt;</c> and
/// <c>&lt;video&gt;</c> cannot send the session cookie's sibling bearer header;
/// keys are unguessable and the store refuses path traversal. Content types
/// come from the ingest allowlist so <c>.html</c>/<c>.js</c> never execute.
///
/// The route doubles as a resizing endpoint: <c>?w=720&amp;f=auto</c> returns a
/// derivative sized for the layout that asked for it. Without those parameters
/// it serves the stored bytes exactly as before, so every URL already baked
/// into a stored article body keeps working.
/// </summary>
internal static class AssetServing
{
    public static void MapAssets(this WebApplication app)
    {
        app.MapGet("/assets/{**key}", Serve);
    }

    private static async Task<IResult> Serve(
        string key,
        IAssetStore store,
        DerivativeCache derivatives,
        HttpContext context,
        CancellationToken cancellation)
    {
        if (!AssetKeys.IsPathSafe(key) || IsDerivativeKey(key))
        {
            return Results.NotFound();
        }

        if (!ImageTransform.TryParse(
                context.Request.Query,
                context.Request.Headers.Accept,
                out var transform,
                out var invalid)
            && invalid is not null)
        {
            return Results.Json(new ErrorBody(invalid), statusCode: StatusCodes.Status400BadRequest);
        }

        var loaded = await store.Get(key, cancellation);
        if (!loaded.IsOk)
        {
            return Results.Json(new ErrorBody("Storage failure"), statusCode: StatusCodes.Status500InternalServerError);
        }

        if (loaded.Value is null)
        {
            return Results.NotFound();
        }

        var bytes = loaded.Value;
        var contentType = AssetFiles.ContentTypeFor(key);

        // SVG is already resolution-independent, and rasterising it would lose
        // the sandbox the tighter CSP below buys us.
        if (transform is not null && contentType != "image/svg+xml")
        {
            if (await derivatives.Get(transform, bytes, cancellation) is { } derived)
            {
                bytes = derived;
                contentType = transform.ContentType;
            }

            if (transform.Negotiated)
            {
                // The response body depends on Accept, so a shared cache must
                // not hand a WebP to a client that never asked for one.
                context.Response.Headers.Vary = "Accept";
            }
        }

        context.Response.Headers.CacheControl = IsMutableKey(key)
            ? "private, no-cache"
            : "public, max-age=86400";

        if (contentType == "image/svg+xml")
        {
            context.Response.Headers.Append(
                "Content-Security-Policy",
                SecurityHeaders.SvgContentSecurityPolicy);
        }

        return Results.File(
            bytes,
            contentType,
            entityTag: EntityTagFor(bytes),
            enableRangeProcessing: true);
    }

    /// <summary>
    /// Derived from the bytes actually being sent, so a resized response and
    /// its original never share a tag. Lets a reader revalidate instead of
    /// re-downloading a screenshot on every visit.
    /// </summary>
    private static Microsoft.Net.Http.Headers.EntityTagHeaderValue EntityTagFor(byte[] bytes) =>
        new($"\"{Convert.ToHexStringLower(SHA256.HashData(bytes))[..32]}\"");

    /// <summary>
    /// The derivative cache shares the asset store, so its keys are addressable
    /// by this route unless they are refused here. Nothing outside the cache
    /// should be able to enumerate or seed it.
    /// </summary>
    private static bool IsDerivativeKey(string key) =>
        key.StartsWith(ImageTransform.DerivativePrefix + "/", StringComparison.Ordinal);

    internal static bool IsMutableKey(string key) =>
        key.StartsWith("profiles/", StringComparison.Ordinal)
        || key.StartsWith("branding/", StringComparison.Ordinal);
}
