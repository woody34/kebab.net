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
/// </summary>
public sealed class SessionTickets(string secret)
{
    public const string CookieName = "kebab.sid";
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

    public string Issue(Session session)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var claims = new List<Claim>
        {
            new("sub", session.Uid),
        };
        if (!string.IsNullOrEmpty(session.Name))
        {
            claims.Add(new Claim("name", session.Name));
        }

        if (!string.IsNullOrEmpty(session.Email))
        {
            claims.Add(new Claim("email", session.Email));
        }

        claims.AddRange(session.Roles.Select(role => new Claim("roles", role.Label())));
        return handler.WriteToken(new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.Add(Lifetime),
            signingCredentials: new SigningCredentials(
                _parameters.IssuerSigningKey,
                SecurityAlgorithms.HmacSha256)));
    }

    public Result<Session, AuthError> Read(string ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return Result<Session, AuthError>.Err(new AuthError.MissingToken());
        }

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(ticket, _parameters, out _);
            var uid = principal.FindFirst("sub")?.Value;
            if (string.IsNullOrEmpty(uid))
            {
                return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Token has no subject"));
            }

            var roles = principal.FindAll("roles")
                .Select(claim => Roles.Named(claim.Value))
                .OfType<Role>()
                .Distinct()
                .ToList();
            return Result<Session, AuthError>.Ok(new Session(
                uid,
                principal.FindFirst("name")?.Value,
                roles,
                principal.FindFirst("email")?.Value));
        }
        catch (Exception error)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message));
        }
    }
}
