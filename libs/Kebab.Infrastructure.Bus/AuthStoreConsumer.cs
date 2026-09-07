using Kebab.Domain;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Auth consumer: replies on <c>kebab.auth.*</c>. Bound on loopback for
/// hermetic tests; compose runs the Better Auth sidecar instead.
/// </summary>
public sealed class AuthStoreConsumer : IHostedService, IDisposable
{
    private readonly List<IDisposable> _bindings = [];

    public AuthStoreConsumer(IMessageBus bus, IAuthVerifier verifier)
    {
        lock (_bindings)
        {
            _bindings.Add(BusBinder.ReplyAuth<AuthSignInWire, SessionWire>(
                bus,
                BusSubjects.AuthSignIn,
                async (incoming, _) =>
                {
                    if (verifier is not ICredentialLogin login)
                    {
                        return Result<SessionWire, AuthError>.Err(
                            new AuthError.InvalidToken("Password sign-in is not configured"));
                    }

                    var signedIn = await login.SignIn(incoming.Email, incoming.Password);
                    return signedIn.IsOk
                        ? Result<SessionWire, AuthError>.Ok(SessionWire.From(signedIn.Value!))
                        : Result<SessionWire, AuthError>.Err(signedIn.Error!);
                }));
            _bindings.Add(BusBinder.ReplyAuth<AuthVerifyWire, SessionWire>(
                bus,
                BusSubjects.AuthVerify,
                async (incoming, _) =>
                {
                    var verified = await verifier.Verify(incoming.Token);
                    return verified.IsOk
                        ? Result<SessionWire, AuthError>.Ok(SessionWire.From(verified.Value!))
                        : Result<SessionWire, AuthError>.Err(verified.Error!);
                }));
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        IDisposable[] bindings;
        lock (_bindings)
        {
            bindings = [.. _bindings];
            _bindings.Clear();
        }

        foreach (var binding in bindings)
        {
            binding.Dispose();
        }
    }
}
