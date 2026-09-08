using Kebab.Application;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;

namespace Kebab.Api;

/// <summary>
/// Turning a session cookie into what its holder may do, right now.
///
/// The ticket establishes only that we issued it and it has not expired. Two
/// live things decide the rest: the registry says whether the session still
/// exists, so a logout or a revocation ends it everywhere at once; and the
/// account directory says what the person's roles are today, so a demotion is
/// seen rather than remembered from sign-in.
/// </summary>
public sealed class CookieSessions(
    SessionTickets tickets,
    ISessionRegistry registry,
    IAuthVerifier auth)
{
    /// <summary>
    /// Resolve the cookie, or say why not. A missing session is
    /// <see cref="AuthError.InvalidToken"/> rather than
    /// <see cref="AuthError.Unavailable"/>: it means signed out, which the
    /// caller answers with 401, where unavailable means the store could not
    /// be reached and must not be read as "not signed in".
    /// </summary>
    public async Task<Result<Session, AuthError>> Resolve(string ticket)
    {
        var read = tickets.Read(ticket);
        if (!read.IsOk)
        {
            return Result<Session, AuthError>.Err(read.Error!);
        }

        var claims = read.Value!;
        var found = await registry.Find(claims.SessionId, Clock.Now());
        if (!found.IsOk)
        {
            // The registry is what makes a logout stick. If it cannot answer,
            // refuse rather than fall back to trusting the cookie.
            return Result<Session, AuthError>.Err(new AuthError.Unavailable(found.Error!.Message));
        }

        if (found.Value is not { } live)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Session is no longer valid"));
        }

        return await Current(live);
    }

    /// <summary>End this session. Everything else holding the same id stops too.</summary>
    public async Task Revoke(string ticket)
    {
        if (tickets.Read(ticket) is { IsOk: true, Value: { } claims })
        {
            _ = await registry.Revoke(claims.SessionId);
        }
    }

    /// <summary>
    /// The roles the person holds now, where the backend can say. An auth
    /// backend that cannot look an account up leaves the roles recorded at
    /// sign-in standing, which is weaker and is why the registry exists as
    /// well: revoking still works whatever the backend can answer.
    /// </summary>
    private async Task<Result<Session, AuthError>> Current(LiveSession live)
    {
        if (auth is not IAccountDirectory directory)
        {
            return Result<Session, AuthError>.Ok(new Session(live.Uid, null, live.Roles, null));
        }

        var account = await directory.Find(live.Uid);
        if (!account.IsOk)
        {
            return Result<Session, AuthError>.Err(account.Error!);
        }

        if (account.Value is not { } current)
        {
            // The account is gone. So is the session.
            _ = await registry.Revoke(live.Id);
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Account no longer exists"));
        }

        return Result<Session, AuthError>.Ok(current);
    }
}
