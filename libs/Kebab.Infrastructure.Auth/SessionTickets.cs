using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Kebab.Domain;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Infrastructure.Auth;

/// <summary>
/// Signed session cookies kebab issues after a successful login. Distinct from
/// machine tokens and from an upstream JWT: the browser never sees the raw
/// credential, and /api/me still attributes writes to the verified session.
///
/// The ticket names a session; it is not one. It carries a subject and a
/// session id and no privileges, because a self-contained ticket cannot be
/// taken back: it re-issued whatever roles were embedded at sign-in for its
/// full lifetime, so logging out left a stolen copy working and demoting
/// someone left their control-panel access standing. What the holder may do is
/// read from the session registry on every request, where it can be changed or
/// removed.
/// </summary>
public sealed class SessionTickets(string secret)
{
    public const string CookieName = "kebab.sid";

    /// <summary>The registered session this ticket names.</summary>
    public const string SessionClaim = "sid";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private readonly TokenValidationParameters _parameters = new()
    {
        ValidateIssuer = false,
        ValidateAudience = false,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
        ClockSkew = TimeSpan.FromMinutes(1),
    };

    /// <summary>
    /// A ticket for one registered session. No roles and no name: everything
    /// the holder is allowed to do is looked up, so nothing here can outlive a
    /// change to it.
    /// </summary>
    public string Issue(string sessionId, string uid, DateTimeOffset expiresAt)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var claims = new List<Claim>
        {
            new("sub", uid),
            new(SessionClaim, sessionId),
        };
        return handler.WriteToken(new JwtSecurityToken(
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(
                _parameters.IssuerSigningKey,
                SecurityAlgorithms.HmacSha256)));
    }

    /// <summary>
    /// The session this ticket names, if the signature and expiry hold. Says
    /// nothing about whether that session is still live, which is the
    /// registry's job: this only establishes that the id is one we issued and
    /// is worth a lookup.
    /// </summary>
    public Result<TicketClaims, AuthError> Read(string ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return Result<TicketClaims, AuthError>.Err(new AuthError.MissingToken());
        }

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(ticket, _parameters, out _);
            var uid = principal.FindFirst("sub")?.Value;
            if (string.IsNullOrEmpty(uid))
            {
                return Result<TicketClaims, AuthError>.Err(new AuthError.InvalidToken("Token has no subject"));
            }

            var sessionId = principal.FindFirst(SessionClaim)?.Value;
            if (string.IsNullOrEmpty(sessionId))
            {
                // A ticket from before sessions were registered. It names no
                // session, so there is nothing to check it against.
                return Result<TicketClaims, AuthError>.Err(
                    new AuthError.InvalidToken("Token names no session"));
            }

            return Result<TicketClaims, AuthError>.Ok(new TicketClaims(sessionId, uid));
        }
        catch (Exception error)
        {
            return Result<TicketClaims, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }
    }
}

/// <summary>What a valid ticket asserts, before anything live is consulted.</summary>
public sealed record TicketClaims(string SessionId, string Uid);
