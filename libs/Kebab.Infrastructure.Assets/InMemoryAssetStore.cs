using Kebab.Domain;

namespace Kebab.Infrastructure.Assets;

public sealed class InMemoryAssetStore(string publicBaseUrl = "/assets") : IAssetStore
{
    private readonly Dictionary<string, byte[]> _store = [];
    private readonly object _gate = new();

    public Task<Result<string, PortError>> Put(
        string key,
        byte[] bytes,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AssetKeys.IsPathSafe(key))
        {
            return Task.FromResult(Result<string, PortError>.Err(
                new PortError.Backend($"Asset key \"{key}\" is not path-safe")));
        }

        lock (_gate)
        {
            _store[key] = bytes;
            return Task.FromResult(Result<string, PortError>.Ok(UrlFor(key)));
        }
    }

    public Task<Result<byte[]?, PortError>> Get(
        string key,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(Result<byte[]?, PortError>.Ok(_store.TryGetValue(key, out var bytes) ? bytes : null));
        }
    }

    public string UrlFor(string key) => $"{publicBaseUrl.TrimEnd('/')}/{key.TrimStart('/')}";
}
