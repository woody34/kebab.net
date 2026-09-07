using Kebab.Domain;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Keeps probing data, object, and auth sidecars until they reply. The API
/// process can listen immediately; <c>/api/health</c> stays 503 so kebab:dev-ui
/// does not start until compose consumers are subscribed. SQL Server's
/// healthcheck start_period is 40s, so giving up after a few seconds is wrong.
/// </summary>
public sealed partial class SidecarReadiness(IMessageBus bus, ILogger<SidecarReadiness> logger) : BackgroundService
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

    public bool Ready { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogWaitingForSidecars(logger);
        var client = new BusClient(bus);
        var attempt = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            attempt++;
            var data = false;
            var objects = false;
            var auth = false;
            try
            {
                var dataTask = ProbeData(client, stoppingToken);
                var objectsTask = ProbeObjects(client, stoppingToken);
                var authTask = ProbeAuth(client, stoppingToken);
                await Task.WhenAll(dataTask, objectsTask, authTask);
                data = await dataTask;
                objects = await objectsTask;
                auth = await authTask;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogSidecarProbeFailed(logger, attempt, error);
            }

            if (data && objects && auth)
            {
                Ready = true;
                LogSidecarsReady(logger);
                return;
            }

            if (attempt == 1 || attempt % 5 == 0)
            {
                LogStillWaiting(
                    logger,
                    attempt,
                    data ? "up" : "down",
                    objects ? "up" : "down",
                    auth ? "up" : "down");
            }

            try
            {
                await Task.Delay(Delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private static async Task<bool> ProbeData(BusClient client, CancellationToken cancellationToken)
    {
        var loaded = await client.Ask<AppearanceWire>(
            BusSubjects.AppearanceLoad,
            new EmptyQuery(),
            cancellationToken);
        return Replied(loaded.IsOk, loaded.Error);
    }

    private static async Task<bool> ProbeObjects(BusClient client, CancellationToken cancellationToken)
    {
        var loaded = await client.Ask<ObjectBody>(
            BusSubjects.ObjectsGet,
            new ObjectGetWire("sidecar-readiness"),
            cancellationToken);
        return Replied(loaded.IsOk, loaded.Error);
    }

    private static async Task<bool> ProbeAuth(BusClient client, CancellationToken cancellationToken)
    {
        var verified = await client.AskSession(
            BusSubjects.AuthVerify,
            new AuthVerifyWire("sidecar-readiness"),
            cancellationToken);
        return verified.Error is not AuthError.Unavailable;
    }

    private static bool Replied<TError>(bool ok, TError? error) =>
        ok || error is not PortError.Backend backend
        || !NatsMessageBus.IsMissingSidecar(new InvalidOperationException(backend.Message));

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "KEBAB_BUS=nats: waiting for docker compose sidecars on kebab.data.*, kebab.objects.*, and kebab.auth.*. SQL Server often takes ~40s before data-sidecar can subscribe. Run: docker compose up -d --build && docker compose ps")]
    private static partial void LogWaitingForSidecars(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sidecar probe failed (attempt {Attempt}).")]
    private static partial void LogSidecarProbeFailed(ILogger logger, int attempt, Exception error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Data, object, and auth sidecars replied.")]
    private static partial void LogSidecarsReady(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Still waiting for compose sidecars (attempt {Attempt}): data={Data} objects={Objects} auth={Auth}. docker compose logs -f data-sidecar object-sidecar auth-sidecar")]
    private static partial void LogStillWaiting(
        ILogger logger,
        int attempt,
        string data,
        string objects,
        string auth);
}
