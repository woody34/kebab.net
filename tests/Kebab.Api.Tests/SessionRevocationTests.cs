using System.Net;
using System.Net.Http.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api.Tests;

/// <summary>
/// F01. The cookie used to be a self-contained ticket carrying the roles held
/// at sign-in, so logging out left a copy taken beforehand working for twelve
/// hours and demoting someone left their access standing. These assert the
/// secure answer.
/// </summary>
public sealed class SessionRevocationTests(KebabWebFactory factory) : IClassFixture<KebabWebFactory>
{
    [Fact]
    public async Task A_cookie_copied_before_logout_stops_working_after_it()
    {
        var cookie = await SignIn("ada@kebab.local", "admin");

        // A second client holding the same cookie, which is what a stolen or
        // retained copy is. It works right up until the session ends.
        Assert.Equal(HttpStatusCode.OK, (await Get("/api/admin/feedback", cookie)).StatusCode);

        var signOut = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        signOut.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().SendAsync(signOut)).StatusCode);

        // Deleting the browser's copy was never enough: the copy is the point.
        var after = await Get("/api/admin/feedback", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Revoking_a_persons_sessions_ends_every_one_of_them()
    {
        var first = await SignIn("ada@kebab.local", "admin");
        var second = await SignIn("ada@kebab.local", "admin");
        Assert.NotEqual(first, second);

        // Deletion, a password reset, a change of privilege: one call ends
        // everything the person is holding, not just the browser that asked.
        var registry = factory.Services.GetRequiredService<ISessionRegistry>();
        Assert.True((await registry.RevokeAllFor("u3")).IsOk);

        // /api/me answers 200 with a null body for a signed-out caller, so an
        // authenticated route is what shows the session is gone.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/api/admin/feedback", first)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/api/admin/feedback", second)).StatusCode);
    }

    [Fact]
    public async Task An_unregistered_session_id_is_refused_even_with_a_valid_signature()
    {
        // Signed by us, names a session that was never opened. The signature
        // was the whole check before; now it only earns a lookup.
        var tickets = factory.Services.GetRequiredService<SessionTickets>();
        var forged = tickets.Issue("never-opened", "u3", DateTimeOffset.UtcNow.AddHours(1));

        var response = await Get("/api/admin/feedback", $"{SessionTickets.CookieName}={forged}");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_expired_session_is_refused_even_if_the_store_has_not_swept_it()
    {
        var registry = factory.Services.GetRequiredService<ISessionRegistry>();
        var tickets = factory.Services.GetRequiredService<SessionTickets>();
        var id = Guid.NewGuid().ToString("N");
        Assert.True((await registry.Open(new LiveSession(
            id,
            "u3",
            [Role.Admin],
            "2026-01-01T00:00:00.000Z",
            "2026-01-01T12:00:00.000Z"))).IsOk);

        // The ticket itself is still in date; the session it names is not.
        var ticket = tickets.Issue(id, "u3", DateTimeOffset.UtcNow.AddHours(1));
        var response = await Get("/api/admin/feedback", $"{SessionTickets.CookieName}={ticket}");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_cookie_carries_no_privileges_of_its_own()
    {
        var cookie = await SignIn("rhea@kebab.local", "reader");
        var ticket = cookie["kebab.sid=".Length..];
        var payload = System.Text.Encoding.UTF8.GetString(
            Base64Url(ticket.Split('.')[1]));

        // Roles in the ticket were what survived a demotion. There are none in
        // it now, and no name or email either: it says which session, and that
        // is looked up.
        Assert.DoesNotContain("roles", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Reader", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("rhea@kebab.local", payload, StringComparison.Ordinal);
        Assert.Contains("sid", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_demotion_takes_effect_on_the_next_request_of_a_live_session()
    {
        // The headline of the finding: a Root demoted in the database kept
        // control-panel access, because the cookie carried the roles it was
        // minted with. Roles are looked up now, so the session sees the change.
        var accounts = new MovableAccounts(new Session("u9", "Temp Root", [Role.Root], "temp@kebab.local"));
        using var host = new MovableAuthFactory(accounts);

        var response = await host.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new { email = "temp@kebab.local", password = "root" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var header = response.Headers.GetValues("Set-Cookie")
            .First(value => value.StartsWith(SessionTickets.CookieName, StringComparison.Ordinal));
        var parsed = SetCookieHeaderValue.Parse(header);
        var cookie = $"{parsed.Name}={parsed.Value}";

        var control = new HttpRequestMessage(HttpMethod.Get, "/api/control/appearance");
        control.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await host.CreateClient().SendAsync(control)).StatusCode);

        accounts.MoveTo([Role.Reader]);

        var after = new HttpRequestMessage(HttpMethod.Get, "/api/control/appearance");
        after.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.CreateClient().SendAsync(after)).StatusCode);
    }

    [Fact]
    public async Task A_deleted_account_ends_the_session_it_was_holding()
    {
        var accounts = new MovableAccounts(new Session("u9", "Temp", [Role.Admin], "temp@kebab.local"));
        using var host = new MovableAuthFactory(accounts);
        var response = await host.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new { email = "temp@kebab.local", password = "root" });
        var parsed = SetCookieHeaderValue.Parse(response.Headers.GetValues("Set-Cookie")
            .First(value => value.StartsWith(SessionTickets.CookieName, StringComparison.Ordinal)));
        var cookie = $"{parsed.Name}={parsed.Value}";

        accounts.Delete();

        var after = new HttpRequestMessage(HttpMethod.Get, "/api/admin/feedback");
        after.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().SendAsync(after)).StatusCode);
    }

    /// <summary>An account whose roles can change while a session is open.</summary>
    internal sealed class MovableAccounts(Session initial) : IAuthVerifier, ICredentialLogin, IAccountDirectory
    {
        private Session? _account = initial;

        public void MoveTo(IReadOnlyList<Role> roles) =>
            _account = _account is null ? null : _account with { Roles = roles };

        public void Delete() => _account = null;

        public Task<Result<Session, AuthError>> Verify(string bearer) =>
            Task.FromResult(_account is { } account
                ? Result<Session, AuthError>.Ok(account)
                : Result<Session, AuthError>.Err(new AuthError.InvalidToken("No such account")));

        public Task<Result<Session, AuthError>> SignIn(string email, string password) => Verify(email);

        public Task<Result<Session?, AuthError>> Find(string uid) =>
            Task.FromResult(Result<Session?, AuthError>.Ok(_account));

        public IReadOnlyList<DemoLogin> DemoLogins() => [];
    }

    private sealed class MovableAuthFactory(MovableAccounts accounts)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuthVerifier>();
                services.AddSingleton<IAuthVerifier>(accounts);
            });
        }
    }

    private static byte[] Base64Url(string segment)
    {
        var padded = segment.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight((padded.Length + 3) / 4 * 4, '='));
    }

    private async Task<string> SignIn(string email, string password)
    {
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login",
            new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var header = response.Headers.GetValues("Set-Cookie")
            .First(value => value.StartsWith(SessionTickets.CookieName, StringComparison.Ordinal));
        var parsed = SetCookieHeaderValue.Parse(header);
        return $"{parsed.Name}={parsed.Value}";
    }

    private Task<HttpResponseMessage> Get(string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return factory.CreateClient().SendAsync(request);
    }
}
