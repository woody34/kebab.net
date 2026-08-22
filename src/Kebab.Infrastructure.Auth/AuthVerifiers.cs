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

public sealed record DemoLogin(string Email, string Password, string Name, IReadOnlyList<string> Roles);

/// <summary>
/// Built-in Development accounts. Bearer tokens stay the map keys so existing
/// tests keep working; email + password is what the login form uses.
/// </summary>
public static class DevAccounts
{
    public const string TokenMap =
        """{"dev-reader":{"uid":"u1","name":"Rhea","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","name":"Rae","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","name":"Ada","email":"ada@kebab.local","password":"admin","roles":["Admin"]}}""";
}

public interface ICredentialLogin
{
    Task<Result<Session, AuthError>> SignIn(string identifier, string password);

    IReadOnlyList<DemoLogin> DemoLogins();
}

public sealed class StaticTokenAuthVerifier : IAuthVerifier, ICredentialLogin
{
    private readonly List<Account> _accounts = [];

    public StaticTokenAuthVerifier(string jsonMap)
    {
        using var document = JsonDocument.Parse(jsonMap);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var uid = entry.Value.GetProperty("uid").GetString()
                ?? throw new InvalidOperationException("static token map is missing uid");
            var name = entry.Value.TryGetProperty("name", out var named) ? named.GetString() : null;
            var email = entry.Value.TryGetProperty("email", out var mailed) ? mailed.GetString() : null;
            var password = entry.Value.TryGetProperty("password", out var secret) ? secret.GetString() : null;
            var roles = entry.Value.GetProperty("roles")
                .EnumerateArray()
                .Select(role => Roles.Named(role.GetString() ?? string.Empty))
                .OfType<Role>()
                .ToList();
            _accounts.Add(new Account(
                entry.Name,
                password ?? entry.Name,
                new Session(uid, name, roles, email)));
        }
    }

    public Task<Result<Session, AuthError>> Verify(string bearer)
    {
        var presented = MachineTokens.Presented(bearer);
        if (string.IsNullOrEmpty(presented))
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.MissingToken()));
        }

        foreach (var account in _accounts)
        {
            if (MachineTokens.Matches(account.Token, presented))
            {
                return Task.FromResult(Result<Session, AuthError>.Ok(account.Session));
            }
        }

        return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid session token")));
    }

    public Task<Result<Session, AuthError>> SignIn(string identifier, string password)
    {
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(password))
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password")));
        }

        Account? matched = null;
        foreach (var account in _accounts)
        {
            if (!Identifies(account, identifier))
            {
                continue;
            }

            matched = account;
            break;
        }

        // Always hash both sides so a missing identifier does not finish
        // faster than a wrong password.
        var configured = matched?.Password ?? identifier;
        if (!MachineTokens.Matches(configured, password) || matched is null)
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password")));
        }

        return Task.FromResult(Result<Session, AuthError>.Ok(matched.Session));
    }

    public IReadOnlyList<DemoLogin> DemoLogins() =>
        _accounts
            .Select(account => new DemoLogin(
                account.Session.Email ?? account.Token,
                account.Password,
                account.Session.Name ?? account.Session.Uid,
                account.Session.Roles.Select(role => role.Label()).ToList()))
            .ToList();

    private static bool Identifies(Account account, string identifier)
    {
        return Equals(account.Session.Email, identifier)
            || Equals(account.Session.Uid, identifier)
            || Equals(account.Session.Name, identifier)
            || Equals(account.Token, identifier);
    }

    private static bool Equals(string? left, string right) =>
        left is not null && left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private sealed record Account(string Token, string Password, Session Session);
}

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
