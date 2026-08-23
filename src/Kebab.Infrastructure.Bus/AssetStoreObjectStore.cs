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

        return result.Value;
    }
}
