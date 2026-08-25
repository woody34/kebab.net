using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Auth client. Sign-in and bearer verify go to <c>kebab.auth.*</c>. Demo
/// shortcuts stay on the host because <see cref="ICredentialLogin.DemoLogins"/>
/// is synchronous. The host still issues <c>kebab.sid</c>.
/// </summary>
public sealed class SidecarAuthPlugin(IMessageBus bus, IReadOnlyList<DemoLogin> demos)
    : IAuthPlugin, IAuthVerifier, ICredentialLogin
{
    private readonly BusClient _client = new(bus);

    public string Id => "sidecar";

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

    public IReadOnlyList<DemoLogin> DemoLogins() => demos;
}
