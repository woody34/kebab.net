using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>Adapts an existing <see cref="IAssetStore"/> body (filesystem today) to the object-store port.</summary>
public sealed class AssetStoreObjectStore(IAssetStore inner) : IObjectStore
{
    public async Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        var result = await inner.Put(key, bytes.ToArray());
        if (!result.IsOk)
        {
            throw new InvalidOperationException(result.Error!.Message);
        }
    }

    public async Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        var result = await inner.Get(key);
        if (!result.IsOk)
        {
            throw new InvalidOperationException(result.Error!.Message);
        }

        // A null byte[] must stay a null ReadOnlyMemory?. Implicit conversion
        // would turn it into an empty memory, and GET would 200 on a miss.
        return result.Value is { } bytes ? bytes : null;
    }
}
