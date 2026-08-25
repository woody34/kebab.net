using System.Net;
using System.Net.Http.Json;
using Kebab.Infrastructure.Auth;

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
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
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
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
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

    private sealed record SessionBody(string Uid, string? Name, string? Email, string[] Roles);

    private sealed record DemoBody(string Email, string Password, string Name, string[] Roles);

    private sealed record PluginBody(string Id);
}
