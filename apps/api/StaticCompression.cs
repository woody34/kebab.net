using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Kebab.Api;

/// <summary>
/// Serves the Brotli and gzip siblings written by the web build
/// (apps/web/tools/precompress.mjs) instead of compressing on every request.
///
/// The encoded files are chosen here rather than by response compression
/// middleware for two reasons. Brotli quality 11 takes long enough that no
/// server would run it per request — runtime middleware settles for quality 5,
/// which costs CPU on every hit and still produces a larger body. And nothing
/// dynamic is compressed at all, so the class of attacks that reads a secret
/// out of a compressed authenticated response never applies.
/// </summary>
internal static class StaticCompression
{
    private const string OriginalPath = "kebab.static.original";

    /// <summary>
    /// The encoding is chosen by the server, so any shared cache has to key on
    /// what the client said it accepts or it will hand Brotli to a client that
    /// cannot read it.
    /// </summary>
    private const string VaryOnEncoding = "Accept-Encoding";

    /// <summary>
    /// Placeholder types so <see cref="StaticFileMiddleware"/> agrees to serve
    /// the encoded file at all; the real type is restored in
    /// <see cref="Decorate"/> from the name the reader actually asked for.
    /// </summary>
    public static FileExtensionContentTypeProvider ContentTypes()
    {
        var provider = new FileExtensionContentTypeProvider();
        provider.Mappings[".br"] = "application/octet-stream";
        provider.Mappings[".gz"] = "application/octet-stream";
        return provider;
    }

    public static IApplicationBuilder UsePrecompressedFiles(this WebApplication app)
    {
        var files = app.Environment.WebRootFileProvider;
        return app.Use(async (context, next) =>
        {
            var path = context.Request.Path.Value;
            if (path is null
                || (!HttpMethods.IsGet(context.Request.Method)
                    && !HttpMethods.IsHead(context.Request.Method)))
            {
                await next();
                return;
            }

            // The encoded copies are an implementation detail of this
            // negotiation. Addressing one directly would hand over a body whose
            // Content-Encoding nobody set, which decodes to nothing useful.
            if (path.EndsWith(".br", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var accepted = context.Request.Headers.AcceptEncoding;
            var encoding = Accepts(accepted, "br") && Exists(files, path + ".br") ? "br"
                : Accepts(accepted, "gzip") && Exists(files, path + ".gz") ? "gzip"
                : null;

            if (encoding is not null)
            {
                context.Items[OriginalPath] = path;
                context.Request.Path = path + (encoding == "br" ? ".br" : ".gz");
                context.Response.Headers.ContentEncoding = encoding;

                // A byte range of a compressed body is not a byte range of the
                // file the client asked for, and the two cannot be reconciled
                // once the encoding header is set.
                context.Request.Headers.Remove("Range");
                context.Request.Headers.Remove("If-Range");
            }

            await next();
        });
    }

    /// <summary>
    /// Restores the content type and applies cache policy against the name the
    /// reader actually asked for. Two cases need the distinction:
    /// <c>main-EB4JZVSS.js.br</c> is still an immutable script, and the SPA
    /// fallback serves index.html under a route URL that must not inherit that
    /// route's name for either decision.
    /// </summary>
    public static void Decorate(
        StaticFileResponseContext ctx,
        IContentTypeProvider types,
        Func<string, string?> cachePolicy)
    {
        var response = ctx.Context.Response;
        response.Headers.Append("Vary", VaryOnEncoding);

        var encoded = ctx.Context.Items.TryGetValue(OriginalPath, out var stored)
            && stored is string original
                ? original
                : null;

        if (encoded is not null && types.TryGetContentType(encoded, out var contentType))
        {
            response.ContentType = contentType;
        }

        var name = encoded is null
            ? ctx.File.Name
            : encoded[(encoded.LastIndexOf('/') + 1)..];
        if (cachePolicy(name) is { } control)
        {
            response.Headers.CacheControl = control;
        }
    }

    private static bool Exists(IFileProvider files, string path) =>
        files.GetFileInfo(path).Exists;

    /// <summary>
    /// Matches a token in an Accept-Encoding list, honouring an explicit
    /// refusal: "gzip;q=0" means the client cannot read gzip.
    /// </summary>
    private static bool Accepts(IEnumerable<string?> header, string token)
    {
        foreach (var value in header)
        {
            if (value is null)
            {
                continue;
            }

            foreach (var part in value.Split(','))
            {
                var candidate = part.Trim();
                var separator = candidate.IndexOf(';');
                var name = (separator < 0 ? candidate : candidate[..separator]).Trim();
                if (!name.Equals(token, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (separator < 0)
                {
                    return true;
                }

                var parameters = candidate[(separator + 1)..].Trim();
                if (!parameters.StartsWith("q=", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                return !double.TryParse(
                        parameters[2..],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var quality)
                    || quality > 0;
            }
        }

        return false;
    }
}
