using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Infrastructure.JwtAuth;

public sealed class JwtAuthVerifier : IAuthVerifier, ICredentialLogin
{
    private readonly TokenValidationParameters _parameters;
    private readonly string _rolesClaim;
    private readonly Dictionary<string, Role> _roleMap;

    public JwtAuthVerifier(string secret, string rolesClaim, IReadOnlyDictionary<string, string> roleMap)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException("JWT auth is selected but no secret is configured.");
        }

        _parameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        _rolesClaim = rolesClaim;
        _roleMap = roleMap.ToDictionary(
            entry => entry.Key,
            entry => Roles.Named(entry.Value) ?? throw new InvalidOperationException(
                $"JWT role map names unknown domain role \"{entry.Value}\""));
    }

    public Task<Result<Session, AuthError>> Verify(string bearer)
    {
        var presented = MachineTokens.Presented(bearer);
        if (string.IsNullOrEmpty(presented))
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.MissingToken()));
        }

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(presented, _parameters, out _);
            var uid = principal.FindFirst("sub")?.Value;
            if (string.IsNullOrEmpty(uid))
            {
                return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Token has no subject")));
            }

            var name = principal.FindFirst("name")?.Value;
            var email = principal.FindFirst("email")?.Value;
            var roles = principal.FindAll(_rolesClaim)
                .Select(claim => claim.Value)
                .Select(MapRole)
                .OfType<Role>()
                .Distinct()
                .ToList();
            return Task.FromResult(Result<Session, AuthError>.Ok(new Session(uid, name, roles, email)));
        }
        catch (Exception error)
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message)));
        }
    }

    public Task<Result<Session, AuthError>> SignIn(string identifier, string password)
    {
        _ = identifier;
        return Verify(password);
    }

    public IReadOnlyList<DemoLogin> DemoLogins() => [];

    private Role? MapRole(string providerName)
    {
        if (_roleMap.Count > 0)
        {
            return _roleMap.TryGetValue(providerName, out var mapped) ? mapped : null;
        }

        return Roles.Named(providerName);
    }
}
