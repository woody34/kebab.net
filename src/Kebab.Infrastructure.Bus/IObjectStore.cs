namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Loopback stand-in for a JetStream Object Store bucket. Asset bytes never
/// travel as JSON on the request-reply subjects.
/// </summary>
public interface IObjectStore
{
    Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default);

    Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default);
}
