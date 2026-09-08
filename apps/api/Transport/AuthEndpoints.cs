using Kebab.Application;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

[ApiController]
public sealed partial class AuthEndpoints(
    IAuthVerifier auth,
    SessionTickets tickets,
    IHostEnvironment environment,
    ForwardedIngress ingress,
    IEventPublisher events,
    ILogger<AuthEndpoints> logger) : ControllerBase
{
    [HttpPost("/api/auth/login")]
    [JsonBody]
    public async Task<IActionResult> Login([FromBody] LoginBody body)
    {
        if (auth is not ICredentialLogin login)
        {
            return this.Error(503, "Password sign-in is not configured");
        }

        // Bounded before anything hashes or compares it: an unbounded password
        // is work an anonymous caller gets to ask for.
        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var email = body.Email?.Trim() ?? string.Empty;
        var password = body.Password ?? string.Empty;
        var signedIn = await login.SignIn(email, password);
        if (!signedIn.IsOk)
        {
            LogSignInRefused(logger, email, signedIn.Error!.Message);
            return this.MapAuth(signedIn.Error!, logger, invalidMessage: "Invalid email or password");
        }

        var session = signedIn.Value!;
        if (!session.HasKbAccess())
        {
            return this.Error(403, "Forbidden");
        }

        IssueCookie(session);
        await new EventAnnouncer(events).Announce(EventAnnouncer.SignedIn(session, Clock.Now()));
        return Ok(HumanMaps.Session(session));
    }

    [HttpPost("/api/auth/logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(SessionTickets.CookieName, CookieSettings());
        return Ok(new { signedOut = true });
    }

    [HttpGet("/api/auth/plugin")]
    public IActionResult AuthSidecar() => Ok(new AuthPluginDto("sidecar"));

    /// <summary>
    /// The one-click accounts the login page offers in development. An empty
    /// list is the answer everywhere else, not a 404: the login page asks on
    /// every visit, and a refused request is a console error on the first page
    /// a production reader ever sees.
    /// </summary>
    [HttpGet("/api/auth/demo")]
    public IActionResult Demo()
    {
        if (!environment.IsDevelopment() || auth is not ICredentialLogin login)
        {
            return Ok(Array.Empty<DemoLoginDto>());
        }

        return Ok(login.DemoLogins().Select(account => new DemoLoginDto(
            account.Email,
            account.Password,
            account.Name,
            account.Roles)).ToList());
    }

    private void IssueCookie(Session session)
    {
        Response.Cookies.Append(
            SessionTickets.CookieName,
            tickets.Issue(session),
            CookieSettings());
    }

    /// <summary>
    /// Secure outside development whatever scheme this hop arrived on. TLS
    /// terminates at the ingress, so keying this off the backend request meant
    /// a session cookie that a browser would happily send over plain HTTP.
    /// Failing closed costs a local developer nothing and an attacker on the
    /// path everything.
    /// </summary>
    private CookieOptions CookieSettings() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps || ingress.RequireSecureTransport,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = SessionTickets.Lifetime,
        IsEssential = true,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in refused for {Email}: {Detail}")]
    private static partial void LogSignInRefused(ILogger logger, string email, string detail);
}

public sealed record LoginBody(string? Email, string? Password);

public sealed record DemoLoginDto(string Email, string Password, string Name, IReadOnlyList<string> Roles);

public sealed record AuthPluginDto(string Id);
