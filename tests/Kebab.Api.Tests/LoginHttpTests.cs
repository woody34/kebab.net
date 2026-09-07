using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Kebab.Api.Tests;

public sealed class LoginHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public LoginHttpTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Signs_in_with_email_and_password_and_issues_a_session_cookie()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "rhea@kebab.local",
            password = "reader",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(SessionTickets.CookieName, response.Headers.GetValues("Set-Cookie").First());
        var session = await response.Content.ReadFromJsonAsync<SessionBody>();
        Assert.Equal("u1", session!.Uid);
        Assert.Equal("Rhea", session.Name);
        Assert.Equal("rhea@kebab.local", session.Email);
        Assert.Contains("Reader", session.Roles);

        var me = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var identity = await me.Content.ReadFromJsonAsync<SessionBody>();
        Assert.Equal("u1", identity!.Uid);
    }

    [Fact]
    public async Task Announces_a_session_signed_in_on_the_event_bus_after_sign_in()
    {
        var bus = _factory.Services.GetRequiredService<IMessageBus>();
        string? subject = null;
        string? json = null;
        using var _ = bus.Subscribe("kebab.events.>", (seen, payload, _) =>
        {
            subject = seen;
            json = Encoding.UTF8.GetString(payload.Span);
            return Task.CompletedTask;
        });

        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "rhea@kebab.local",
            password = "reader",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("kebab.events.session.u1", subject);
        using var document = JsonDocument.Parse(json!);
        Assert.Equal("session.signed-in", document.RootElement.GetProperty("type").GetString());
        Assert.Equal("session", document.RootElement.GetProperty("aggregateType").GetString());
        Assert.Equal("u1", document.RootElement.GetProperty("aggregateId").GetString());
        Assert.Equal(
            "rhea@kebab.local",
            document.RootElement.GetProperty("payload").GetProperty("email").GetString());
        Assert.Contains(
            "Reader",
            document.RootElement.GetProperty("payload").GetProperty("roles").EnumerateArray()
                .Select(item => item.GetString()));
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reader", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_password_does_not_issue_a_cookie()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "rhea@kebab.local",
            password = "nope",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal("null", await Identity(client));
    }

    [Fact]
    public async Task A_wrong_password_does_not_announce_a_signed_in_event()
    {
        var bus = _factory.Services.GetRequiredService<IMessageBus>();
        string? subject = null;
        using var _ = bus.Subscribe("kebab.events.>", (seen, _, _) =>
        {
            subject = seen;
            return Task.CompletedTask;
        });

        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "rhea@kebab.local",
            password = "nope",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(subject);
    }

    [Fact]
    public async Task Sign_out_clears_the_session_cookie()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "ada@kebab.local",
            password = "admin",
        })).StatusCode);

        var signedOut = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, signedOut.StatusCode);
        Assert.Equal("null", await Identity(client));
    }

    /// <summary>
    /// A reader who has never signed in is the login page's normal visitor, and
    /// the page probes this endpoint on every visit. Refusing that probe would
    /// put an error in the console of an ordinary, working page.
    /// </summary>
    [Fact]
    public async Task An_anonymous_caller_is_told_they_are_nobody()
    {
        var response = await _factory.CreateClient().GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("null", (await response.Content.ReadAsStringAsync()).Trim());
    }

    [Fact]
    public async Task A_forged_session_cookie_is_nobody_rather_than_an_error()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "kebab.sid=not-a-real-ticket");

        Assert.Equal("null", await Identity(client));
    }

    /// <summary>The body of /api/me, as raw JSON.</summary>
    private static async Task<string> Identity(HttpClient client)
    {
        var response = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadAsStringAsync()).Trim();
    }

    [Fact]
    public async Task A_bearer_token_still_authorizes_without_a_cookie()
    {
        var client = _factory.CreateClient("dev-admin");
        var me = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Reports_the_loaded_auth_plugin_id()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/auth/plugin");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PluginBody>();
        Assert.Equal("sidecar", body!.Id);
    }

    [Fact]
    public async Task Development_demo_accounts_include_the_built_in_logins()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/auth/demo");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var accounts = await response.Content.ReadFromJsonAsync<DemoBody[]>();
        Assert.Contains(accounts!, account => account.Email == "ada@kebab.local" && account.Password == "admin");
        Assert.Contains(accounts!, account => account.Email == "root@kebab.local" && account.Password == "root");
    }

    /// <summary>
    /// The login page asks for these on every visit. Outside development there
    /// are none, and that has to read as an empty list rather than a refusal,
    /// or every production sign-in starts with a 404 in the console.
    /// </summary>
    [Fact]
    public async Task Outside_development_demo_accounts_are_an_empty_list()
    {
        using var production = new ProductionFactory();
        var response = await production.CreateClient().GetAsync("/api/auth/demo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<DemoBody[]>())!);
    }

    private sealed record SessionBody(string Uid, string? Name, string? Email, string[] Roles);

    private sealed record DemoBody(string Email, string Password, string Name, string[] Roles);

    private sealed record PluginBody(string Id);
}

/// <summary>The same app as KebabWebFactory, hosted as it is in production.</summary>
public sealed class ProductionFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("KEBAB_SESSION_SECRET", "production-factory-session-secret-0123456789");
        builder.UseSetting("KEBAB_BUS", "loopback");
        builder.UseSetting("KEBAB_DEV_TOKENS", "{}");
    }
}

public sealed class AuthSidecarDownFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings());
        builder.ConfigureServices(services =>
            services.AddSingleton<IAuthVerifier>(new DownAuth()));
    }

    private sealed class DownAuth : IAuthVerifier, ICredentialLogin
    {
        public Task<Result<Session, AuthError>> Verify(string bearer) =>
            Task.FromResult(Result<Session, AuthError>.Err(
                new AuthError.Unavailable("No sidecar is subscribed to \"kebab.auth.signIn\".")));

        public Task<Result<Session, AuthError>> SignIn(string identifier, string password) => Verify(identifier);

        public IReadOnlyList<DemoLogin> DemoLogins() => [];
    }
}

public sealed class AuthSidecarDownHttpTests : IClassFixture<AuthSidecarDownFactory>
{
    private readonly HttpClient _client;

    public AuthSidecarDownHttpTests(AuthSidecarDownFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Sign_in_is_service_unavailable_when_the_auth_sidecar_does_not_reply()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "ada@kebab.local",
            password = "admin",
        });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Contains("sidecar", body!["error"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
    }
}
