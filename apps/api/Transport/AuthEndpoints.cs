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
    ILoginThrottle throttle,
    LoginThrottlePolicy policy,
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

        // Counted against the account and the caller, because one attacker
        // spraying many accounts and many callers on one account are different
        // shapes and either alone leaves the other unbounded.
        var subjects = new[] { LoginSubjects.Account(email), LoginSubjects.Client(CallerAddress()) };
        var refused = await throttle.RefusedUntil(subjects, Clock.Now());
        if (!refused.IsOk)
        {
            // The counter is the thing standing between an anonymous caller and
            // unbounded hashing. If it cannot answer, do not guess in the
            // attacker's favour.
            return this.StorageFailure(logger, refused.Error!.Message);
        }

        if (refused.Value is { } until)
        {
            return TooManyAttempts(until);
        }

        var signedIn = await login.SignIn(email, password);
        if (!signedIn.IsOk)
        {
            LogSignInRefused(logger, email, signedIn.Error!.Message);
            // Counted, but still answered as what it was. The attempt that
            // reaches the limit is a wrong password like the ones before it;
            // the next one is the one that gets turned away.
            _ = await throttle.Fail(subjects, Clock.Now(), policy);
            return this.MapAuth(signedIn.Error!, logger, invalidMessage: "Invalid email or password");
        }

        _ = await throttle.Succeed(subjects);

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

    /// <summary>
    /// 429 with the wait, and no password checked to get here. The message
    /// says nothing about whether the account exists: a refusal that
    /// distinguished them would be a way to enumerate accounts by tripping the
    /// limit on purpose.
    /// </summary>
    private ObjectResult TooManyAttempts(string until)
    {
        var wait = Clock.Parse(until) - DateTimeOffset.UtcNow;
        var seconds = (int)Math.Max(1, Math.Ceiling(wait.TotalSeconds));
        Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return this.Error(429, "Too many sign-in attempts. Try again later.");
    }

    /// <summary>
    /// Whoever the connection says is calling. Behind an ingress this is the
    /// forwarded address, but only where <see cref="ForwardedIngress"/> was
    /// told to trust one; otherwise a caller could rotate a header and buy
    /// itself a fresh budget on every attempt.
    /// </summary>
    private string? CallerAddress() => HttpContext.Connection.RemoteIpAddress?.ToString();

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
