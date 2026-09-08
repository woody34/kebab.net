using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Auth client. Sign-in and bearer verify go to <c>kebab.auth.*</c>. Demo
/// shortcuts stay on the host because <see cref="ICredentialLogin.DemoLogins"/>
/// is synchronous. The host still issues <c>kebab.sid</c>.
/// </summary>
public sealed class BusAuthClient(IMessageBus bus, IReadOnlyList<DemoLogin> demos)
    : IAuthVerifier, ICredentialLogin, IAccountDirectory
{
    private readonly BusClient _client = new(bus);

    public Task<Result<Session, AuthError>> Verify(string bearer)
    {
        if (string.IsNullOrWhiteSpace(bearer))
        {
            return Task.FromResult(Result<Session, AuthError>.Err(new AuthError.MissingToken()));
        }

        return _client.AskSession(BusSubjects.AuthVerify, new AuthVerifyWire(bearer));
    }

    public Task<Result<Session, AuthError>> SignIn(string identifier, string password) =>
        _client.AskSession(BusSubjects.AuthSignIn, new AuthSignInWire(identifier, password));

    /// <summary>
    /// The account as it stands now, so a role changed since sign-in is seen
    /// rather than remembered. A backend that does not answer this leaves the
    /// roles recorded at sign-in standing until the session ends.
    /// </summary>
    public async Task<Result<Session?, AuthError>> Find(string uid)
    {
        var found = await _client.Ask<SessionWire?>(BusSubjects.AuthAccount, new UidCommand(uid));
        if (!found.IsOk)
        {
            return Result<Session?, AuthError>.Err(new AuthError.Unavailable(found.Error!.Message));
        }

        return Result<Session?, AuthError>.Ok(found.Value?.ToSession());
    }

    public IReadOnlyList<DemoLogin> DemoLogins() => demos;
}
