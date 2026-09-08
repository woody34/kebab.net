namespace Kebab.Api;

/// <summary>
/// Browser-facing security headers for every response, including the SPA
/// shell, JSON APIs, and <c>/assets</c>. CSP is appended (not replaced) so
/// SVG responses can add a tighter sandbox policy on top.
/// </summary>
internal static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; "
        + "base-uri 'self'; "
        + "form-action 'self'; "
        + "frame-ancestors 'none'; "
        + "object-src 'none'; "
        // 'wasm-unsafe-eval' compiles WebAssembly and nothing else — it does
        // not permit eval() or new Function(). The assistant's fallback model
        // runs as WebAssembly on WebGPU, and its weights come from the WebLLM
        // CDNs named in connect-src.
        + "script-src 'self' 'wasm-unsafe-eval'; "
        + "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; "
        + "font-src 'self' https://fonts.gstatic.com; "
        + "img-src 'self' data: blob:; "
        + "media-src 'self' blob:; "
        + "connect-src 'self' https://huggingface.co https://*.huggingface.co https://*.hf.co https://raw.githubusercontent.com; "
        + "worker-src 'self' blob:";

    public const string SvgContentSecurityPolicy = "default-src 'none'; sandbox";

    public static IApplicationBuilder UseKebabSecurityHeaders(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                Apply(context);
                return Task.CompletedTask;
            });
            await next();
        });
        return app;
    }

    internal static void Apply(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] =
            "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers.Append("Content-Security-Policy", ContentSecurityPolicy);

        // Outside development this is sent whether or not this hop arrived over
        // TLS. The reader's connection to the ingress is what the header is
        // about, and the ingress speaks plain HTTP to us; a browser ignores the
        // header on a genuinely insecure response anyway, so the failure mode
        // of sending it is nothing and the failure mode of withholding it is a
        // first request in the clear.
        if (context.Request.IsHttps
            || context.RequestServices.GetService<ForwardedIngress>()?.RequireSecureTransport == true)
        {
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }

        ApplyApiCachePolicy(context, headers);
    }

    /// <summary>
    /// Every JSON route answers for one signed-in reader, so none of it may be
    /// stored: not by a shared cache, not on disk, not in the back/forward
    /// cache of a browser someone else later borrows. Sending nothing, which is
    /// what these routes did before, leaves that to heuristics.
    ///
    /// <c>/assets</c> is deliberately excluded — it sets its own policy, which
    /// distinguishes immutable content-addressed media from a profile photo
    /// that changes under a fixed key.
    /// </summary>
    private static void ApplyApiCachePolicy(HttpContext context, IHeaderDictionary headers)
    {
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        headers.CacheControl = "no-store";
        // A cache that ignores no-store must at least not confuse two readers.
        headers.Append("Vary", "Cookie");
    }
}
