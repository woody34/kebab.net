using Kebab.Domain;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Waits until data and auth sidecars answer one request so <c>kebab:dev</c>
/// does not listen until compose consumers are subscribed. A timeout logs and
/// continues — later requests still retry on no-responders.
/// </summary>
public sealed class SidecarReadiness(IMessageBus bus, ILogger<SidecarReadiness> logger) : IHostedService
{
    private const int Attempts = 12;
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(200);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var client = new BusClient(bus);
        await Task.WhenAll(
            Wait("data", BusSubjects.AppearanceLoad, () => ProbeData(client, cancellationToken), cancellationToken),
            Wait("auth", BusSubjects.AuthVerify, () => ProbeAuth(client, cancellationToken), cancellationToken));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task Wait(
        string name,
        string subject,
        Func<Task<bool>> probe,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            if (await probe())
            {
                logger.LogInformation("The {Name} sidecar replied on {Subject}.", name, subject);
                return;
            }

            logger.LogWarning(
                "Waiting for the {Name} sidecar on {Subject} (attempt {Attempt}/{Attempts}).",
                name,
                subject,
                attempt,
                Attempts);
            await Task.Delay(Delay, cancellationToken);
        }

        logger.LogError(
            "No sidecar replied on {Subject}. Sign-in and branding will fail until docker compose sidecars are running.",
            subject);
    }

    private static async Task<bool> ProbeData(BusClient client, CancellationToken cancellationToken)
    {
        var loaded = await client.Ask<AppearanceWire>(
            BusSubjects.AppearanceLoad,
            new EmptyQuery(),
            cancellationToken);
        return loaded.IsOk || loaded.Error is not PortError.Backend backend
            || !NatsMessageBus.IsMissingSidecar(new InvalidOperationException(backend.Message));
    }

    private static async Task<bool> ProbeAuth(BusClient client, CancellationToken cancellationToken)
    {
        var verified = await client.AskSession(
            BusSubjects.AuthVerify,
            new AuthVerifyWire("sidecar-readiness"),
            cancellationToken);
        return verified.Error is not AuthError.Unavailable;
    }
}
