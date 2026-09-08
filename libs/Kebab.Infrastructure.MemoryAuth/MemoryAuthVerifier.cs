using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;

namespace Kebab.Infrastructure.MemoryAuth;

/// <summary>
/// Built-in Development accounts. Bearer tokens stay the map keys so existing
/// tests keep working; email + password is what the login form uses.
/// </summary>
public static class MemoryAuthAccounts
{
    public const string TokenMap =
        """{"dev-reader":{"uid":"u1","name":"Rhea","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","name":"Rae","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","name":"Ada","email":"ada@kebab.local","password":"admin","roles":["Admin"]},"dev-root":{"uid":"u0","name":"Root","email":"root@kebab.local","password":"root","roles":["Root"]}}""";
}

public sealed class MemoryAuthVerifier : IAuthVerifier, ICredentialLogin, IAccountDirectory
{
    private readonly List<Account> _accounts = [];

    public MemoryAuthVerifier(string jsonMap)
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

        var configured = matched?.Password ?? identifier;
        if (!MachineTokens.Matches(configured, password) || matched is null)
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password")));
        }

        return Task.FromResult(Result<Session, AuthError>.Ok(matched.Session));
    }

    /// <summary>
    /// The account as it stands now. In-memory accounts never change, so this
    /// always agrees with sign-in; it exists so the session path has one shape
    /// whatever backend is configured, and so tests can move a role and watch
    /// a live session lose the privilege.
    /// </summary>
    public Task<Result<Session?, AuthError>> Find(string uid)
    {
        var matched = _accounts.FirstOrDefault(account =>
            string.Equals(account.Session.Uid, uid, StringComparison.Ordinal));
        return Task.FromResult(Result<Session?, AuthError>.Ok(matched?.Session));
    }

    public IReadOnlyList<DemoLogin> DemoLogins() =>
        _accounts
            .Select(account => new DemoLogin(
                account.Session.Email ?? account.Token,
                account.Password,
                account.Session.Name ?? account.Session.Uid,
                account.Session.Roles.Select(role => role.Label()).ToList()))
            .ToList();

    private static bool Identifies(Account account, string identifier) =>
        Equals(account.Session.Email, identifier)
        || Equals(account.Session.Uid, identifier)
        || Equals(account.Session.Name, identifier)
        || Equals(account.Token, identifier);

    private static bool Equals(string? left, string right) =>
        left is not null && left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private sealed record Account(string Token, string Password, Session Session);
}
