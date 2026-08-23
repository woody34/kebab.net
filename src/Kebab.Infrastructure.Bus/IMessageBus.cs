namespace Kebab.Infrastructure.Bus;

public delegate Task<ReadOnlyMemory<byte>> BusReplyHandler(
    ReadOnlyMemory<byte> payload,
    CancellationToken cancellationToken);

public delegate Task BusHandler(
    string subject,
    ReadOnlyMemory<byte> payload,
    CancellationToken cancellationToken);

/// <summary>
/// Process-local stand-in for core NATS request-reply and publish. A NATS
/// adapter can implement this later without changing bus clients.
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
