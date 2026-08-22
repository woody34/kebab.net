using Kebab.Domain;

namespace Kebab.Infrastructure.Assets;

public sealed class FileSystemAssetStore(string rootDirectory, string publicBaseUrl) : IAssetStore
{
    public async Task<Result<string, PortError>> Put(string key, byte[] bytes, string contentType)
    {
        try
        {
            var path = Path.Combine(rootDirectory, key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
            _ = contentType;
            return Result<string, PortError>.Ok(UrlFor(key));
        }
        catch (Exception error)
        {
            return Result<string, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<byte[]?, PortError>> Get(string key)
    {
        try
        {
            var path = Path.Combine(rootDirectory, key.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                return Result<byte[]?, PortError>.Ok(null);
            }

            return Result<byte[]?, PortError>.Ok(await File.ReadAllBytesAsync(path));
        }
        catch (Exception error)
        {
            return Result<byte[]?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public string UrlFor(string key) => $"{publicBaseUrl.TrimEnd('/')}/{key.TrimStart('/')}";
}

public sealed class InMemoryAssetStore(string publicBaseUrl = "/assets") : IAssetStore
{
    private readonly Dictionary<string, byte[]> _store = [];
    private readonly object _gate = new();

    public Task<Result<string, PortError>> Put(string key, byte[] bytes, string contentType)
    {
        lock (_gate)
        {
            _store[key] = bytes;
            _ = contentType;
            return Task.FromResult(Result<string, PortError>.Ok(UrlFor(key)));
        }
    }

    public Task<Result<byte[]?, PortError>> Get(string key)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<byte[]?, PortError>.Ok(_store.TryGetValue(key, out var bytes) ? bytes : null));
        }
    }

    public string UrlFor(string key) => $"{publicBaseUrl.TrimEnd('/')}/{key.TrimStart('/')}";
}
