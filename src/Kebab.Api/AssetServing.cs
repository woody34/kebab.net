using Kebab.Application;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;

namespace Kebab.Api;

/// <summary>
/// Public media route. Remains unauthenticated because <c>&lt;img&gt;</c> and
/// <c>&lt;video&gt;</c> cannot send the session cookie's sibling bearer header;
/// keys are unguessable and the store refuses path traversal. Content types
/// come from the ingest allowlist so <c>.html</c>/<c>.js</c> never execute.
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
        HttpContext context,
        CancellationToken cancellation)
    {
        if (!AssetKeys.IsPathSafe(key))
        {
            return Results.NotFound();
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

        var contentType = AssetFiles.ContentTypeFor(key);
        context.Response.Headers.CacheControl = IsMutableKey(key)
            ? "private, no-cache"
            : "public, max-age=86400";

        if (contentType == "image/svg+xml")
        {
            context.Response.Headers.Append(
                "Content-Security-Policy",
                SecurityHeaders.SvgContentSecurityPolicy);
        }

        return Results.File(loaded.Value, contentType, enableRangeProcessing: true);
    }

    internal static bool IsMutableKey(string key) =>
        key.StartsWith("profiles/", StringComparison.Ordinal)
        || key.StartsWith("branding/", StringComparison.Ordinal);
}
