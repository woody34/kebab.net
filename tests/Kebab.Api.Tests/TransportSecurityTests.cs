using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api.Tests;

/// <summary>
/// F04. TLS ends at the ingress and the container is spoken to over plain
/// HTTP, so the app cannot learn the reader's scheme from its own request.
/// These assert the secure answer, not the one the audit reproduced.
/// </summary>
public sealed class TransportSecurityTests
{
    [Fact]
    public async Task A_production_login_issues_a_secure_cookie_over_a_plain_backend_hop()
    {
        using var factory = Deployed();
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new { email = "rhea@kebab.local", password = "reader" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cookie = SessionCookie(response);
        // The request arrived on http. Keying Secure off that is what let a
        // session cookie travel in the clear.
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
    }

    [Fact]
    public async Task A_deployed_response_carries_hsts_even_though_the_backend_hop_is_plain()
    {
        using var factory = Deployed();
        var response = await factory.CreateClient().GetAsync("/api/me");
        Assert.True(
            response.Headers.TryGetValues("Strict-Transport-Security", out var values),
            "No Strict-Transport-Security header");
        Assert.Contains("max-age=31536000", string.Join(";", values!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Development_still_issues_a_usable_cookie_over_plain_http()
    {
        using var factory = new KebabWebFactory();
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new { email = "rhea@kebab.local", password = "reader" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Secure on a local http origin would be a cookie the browser drops.
        Assert.False(SessionCookie(response).Secure);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task An_untrusted_caller_cannot_assert_its_own_scheme_or_address()
    {
        // No proxy is configured, so the forwarding middleware is not even
        // registered and these headers are inert data.
        using var factory = new KebabWebFactory();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email = "rhea@kebab.local", password = "reader" }),
        };
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.9");

        var response = await factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Believing the header here would mean any caller could flip the app's
        // idea of the scheme, and of who is calling it.
        Assert.False(SessionCookie(response).Secure);
    }

    /// <summary>A host configured the way a deployment behind an ingress is.</summary>
    private static WebApplicationFactory<Program> Deployed() =>
        new DeployedFactory();

    private static SetCookieHeaderValue SessionCookie(HttpResponseMessage response)
    {
        var header = Assert.Single(
            response.Headers.GetValues("Set-Cookie").Where(value =>
                value.StartsWith("kebab.sid=", StringComparison.Ordinal)));
        return SetCookieHeaderValue.Parse(header);
    }

    private sealed class DeployedFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            var settings = KebabWebFactory.HermeticSettings();
            settings["KEBAB_TRUSTED_PROXIES"] = "ingress";
            KebabWebFactory.Harden(builder, settings);
        }
    }
}
