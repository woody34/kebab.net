using System.Net;
using Kebab.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Kebab.Api.Tests;

public sealed class SecurityHeadersTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public SecurityHeadersTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Api_responses_carry_the_browser_security_headers()
    {
        var response = await _factory.CreateClient().GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertHeaders(response);
    }

    [Fact]
    public async Task Config_json_carries_the_browser_security_headers()
    {
        var response = await _factory.CreateClient().GetAsync("/config.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertHeaders(response);
    }

    [Fact]
    public async Task A_served_asset_is_not_sniffable_and_does_not_cache_a_profile_photo()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("profiles/u1/photo.png", [137, 80, 78, 71])).IsOk);
        Assert.True((await store.Put("docs/shot.png", [137, 80, 78, 71])).IsOk);

        var client = await _factory.CreateReaderClient();
        var photo = await client.GetAsync("/assets/profiles/u1/photo.png");
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        AssertHeaders(photo);
        Assert.Contains("no-cache", photo.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);

        var shot = await client.GetAsync("/assets/docs/shot.png");
        Assert.Equal(HttpStatusCode.OK, shot.StatusCode);
        Assert.Equal(86400, shot.Headers.CacheControl?.MaxAge?.TotalSeconds);
        // A session was needed for it, so a shared cache may not keep it: the
        // bytes would outlive the access that earned them.
        Assert.True(shot.Headers.CacheControl?.Private);
    }

    private static void AssertHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Header(response, "Referrer-Policy"));
        Assert.Equal("same-origin", Header(response, "Cross-Origin-Opener-Policy"));
        Assert.Equal("same-origin", Header(response, "Cross-Origin-Resource-Policy"));
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", csp, StringComparison.Ordinal);
        // WebAssembly compilation is allowed for the assistant's fallback
        // model; eval() and new Function() stay banned.
        Assert.Contains("'wasm-unsafe-eval'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-eval'", csp, StringComparison.Ordinal);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
            ? string.Join(",", values)
            : response.Content.Headers.TryGetValues(name, out var contentValues)
                ? string.Join(",", contentValues)
                : "";
}
