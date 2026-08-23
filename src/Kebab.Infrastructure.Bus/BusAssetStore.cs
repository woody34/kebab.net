using Kebab.Domain;
using Kebab.Infrastructure.Assets;

namespace Kebab.Infrastructure.Bus;

public sealed class BusAssetStore(IObjectStore objects, string publicBaseUrl) : IAssetStore
{
    public async Task<Result<string, PortError>> Put(string key, byte[] bytes)
    {
        if (!AssetKeys.IsPathSafe(key))
        {
            return Result<string, PortError>.Err(
                new PortError.Backend($"Asset key \"{key}\" is not path-safe"));
        }

        try
        {
            await objects.Put(key, bytes);
            return Result<string, PortError>.Ok(UrlFor(key));
        }
        catch (Exception error)
        {
            return Result<string, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<byte[]?, PortError>> Get(string key)
    {
        if (!AssetKeys.IsPathSafe(key))
        {
            return Result<byte[]?, PortError>.Ok(null);
        }

        try
        {
            var stored = await objects.Get(key);
            return Result<byte[]?, PortError>.Ok(stored is { } bytes ? bytes.ToArray() : null);
        }
        catch (Exception error)
        {
            return Result<byte[]?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public string UrlFor(string key) => $"{publicBaseUrl.TrimEnd('/')}/{key.TrimStart('/')}";
}
