using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Generic host for a NATS consumer process. Sidecars bind
/// <see cref="DataConsumer"/>, <see cref="ObjectStoreConsumer"/>, or
/// <see cref="AuthStoreConsumer"/> and run until SIGTERM.
/// </summary>
public static class NatsSidecar
{
    public static string NatsUrl() =>
        Environment.GetEnvironmentVariable("KEBAB_NATS_URL")
        ?? Environment.GetEnvironmentVariable("NATS_URL")
        ?? throw new InvalidOperationException("KEBAB_NATS_URL or NATS_URL is required.");

    public static string Require(string key) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{key} is required.");

    public static bool Truthy(string? value) =>
        value is not null && value.Trim() is "1" or "true" or "TRUE" or "yes" or "YES";

    public static IReadOnlyDictionary<string, string> RoleMap(string? json)
    {
        var raw = string.IsNullOrWhiteSpace(json) ? "{}" : json;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(raw)
            ?? throw new InvalidOperationException("Role map JSON is malformed.");
    }

    public static async Task RunAsync(
        Func<IMessageBus, IHostedService> bind,
        CancellationToken cancellationToken = default)
    {
        var builder = Host.CreateApplicationBuilder();
        var nats = new NatsMessageBus(NatsUrl(), retryOnInitialConnect: true);
        builder.Services.AddSingleton(nats);
        builder.Services.AddSingleton<IMessageBus>(nats);
        builder.Services.AddHostedService(_ => nats);
        using var host = builder.Build();
        // The generic host constructs every IHostedService before any
        // StartAsync. Binding in that window would SubscribeCoreAsync before
        // the connection exists. Connect first, then bind consumers.
        await host.StartAsync(cancellationToken);
        var consumer = bind(nats);
        await consumer.StartAsync(cancellationToken);
        Console.WriteLine("kebab sidecar subscribed");
        try
        {
            await host.WaitForShutdownAsync(cancellationToken);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
            if (consumer is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
