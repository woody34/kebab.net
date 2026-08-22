using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kebab.Domain;
using Microsoft.IdentityModel.Tokens;

namespace Kebab.Infrastructure.Auth;

public static class MachineTokens
{
    /// <summary>
    /// Constant-time equality over SHA-256 digests of both sides: no early exit
    /// on the first differing byte and no length leak, without padding games.
    /// </summary>
    public static bool Matches(string? configured, string presented)
    {
        if (string.IsNullOrEmpty(configured))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(configured)),
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)));
    }

    public static string? Presented(string? authorization)
    {
        if (string.IsNullOrWhiteSpace(authorization))
        {
            return null;
        }

        var value = authorization.Trim();
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? value["Bearer ".Length..].Trim()
            : value;
    }
}

public sealed class StaticTokenAuthVerifier : IAuthVerifier
{
    private readonly Dictionary<string, Session> _sessions;

    public StaticTokenAuthVerifier(string jsonMap)
    {
        _sessions = [];
        using var document = JsonDocument.Parse(jsonMap);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var uid = entry.Value.GetProperty("uid").GetString()
                ?? throw new InvalidOperationException("static token map is missing uid");
            var name = entry.Value.TryGetProperty("name", out var named) ? named.GetString() : null;
            var roles = entry.Value.GetProperty("roles")
                .EnumerateArray()
                .Select(role => Roles.Named(role.GetString() ?? string.Empty))
                .OfType<Role>()
                .ToList();
            _sessions[entry.Name] = new Session(uid, name, roles);
        }
    }

    public Task<Result<Session, AuthError>> Verify(string bearer)
    {
        var presented = MachineTokens.Presented(bearer);
        if (string.IsNullOrEmpty(presented))
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.MissingToken()));
        }

        foreach (var (token, session) in _sessions)
        {
            if (MachineTokens.Matches(token, presented))
            {
                return Task.FromResult(Result<Session, AuthError>.Ok(session));
            }
        }

        return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid session token")));
    }
}

public sealed class JwtAuthVerifier : IAuthVerifier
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
            // The default inbound-claims map renames "sub" to NameIdentifier and
            // would leave FindFirst("sub") empty; read the raw claim names.
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(presented, _parameters, out _);
            var uid = principal.FindFirst("sub")?.Value;
            if (string.IsNullOrEmpty(uid))
            {
                return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Token has no subject")));
            }

            var name = principal.FindFirst("name")?.Value;
            var roles = principal.FindAll(_rolesClaim)
                .Select(claim => claim.Value)
                .Select(MapRole)
                .OfType<Role>()
                .Distinct()
                .ToList();
            return Task.FromResult(Result<Session, AuthError>.Ok(new Session(uid, name, roles)));
        }
        catch (Exception error)
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken(error.Message)));
        }
    }

    /// <summary>
    /// A configured role map is exhaustive: raw claim values it does not name
    /// grant nothing. Only with no map at all do provider role names pass
    /// through by domain-role name.
    /// </summary>
    private Role? MapRole(string providerName)
    {
        if (_roleMap.Count > 0)
        {
            return _roleMap.TryGetValue(providerName, out var mapped) ? mapped : null;
        }

        return Roles.Named(providerName);
    }
}
