namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Object-store port. The API talks to it through <c>kebab.objects.*</c>
/// (base64 JSON envelopes). Bytes stay off <c>kebab.data.*</c>.
/// </summary>
public interface IObjectStore
{
    Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default);

    Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default);
}
