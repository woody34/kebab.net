namespace Kebab.Infrastructure.Bus;

public delegate Task<ReadOnlyMemory<byte>> BusReplyHandler(
    ReadOnlyMemory<byte> payload,
    CancellationToken cancellationToken);

public delegate Task BusHandler(
    string subject,
    ReadOnlyMemory<byte> payload,
    CancellationToken cancellationToken);

/// <summary>
/// Core NATS request-reply and publish. Loopback is the in-process stand-in;
/// <see cref="NatsMessageBus"/> is the brokered adapter.
/// </summary>
public interface IMessageBus
{
    IDisposable Reply(string subject, BusReplyHandler handler);

    IDisposable Subscribe(string subject, BusHandler handler);

    Task<ReadOnlyMemory<byte>> Request(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default);

    Task Publish(
        string subject,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default);
}
