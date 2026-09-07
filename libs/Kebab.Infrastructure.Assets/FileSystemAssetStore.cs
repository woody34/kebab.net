using Kebab.Domain;

namespace Kebab.Infrastructure.Assets;

public sealed class FileSystemAssetStore(string rootDirectory, string publicBaseUrl) : IAssetStore
{
    public async Task<Result<string, PortError>> Put(
        string key,
        byte[] bytes,
        CancellationToken cancellationToken = default)
    {
        if (!AssetKeys.IsPathSafe(key))
        {
            return Result<string, PortError>.Err(
                new PortError.Backend($"Asset key \"{key}\" is not path-safe"));
        }

        try
        {
            var path = Resolve(key);
            if (path is null)
            {
                return Result<string, PortError>.Err(
                    new PortError.Backend($"Asset key \"{key}\" escapes the asset root"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes, cancellationToken);
            return Result<string, PortError>.Ok(UrlFor(key));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return Result<string, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<byte[]?, PortError>> Get(
        string key,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // A key that resolves outside the root is treated as not found rather
            // than an error, so probing yields nothing distinguishable.
            var path = Resolve(key);
            if (path is null || !File.Exists(path))
            {
                return Result<byte[]?, PortError>.Ok(null);
            }

            return Result<byte[]?, PortError>.Ok(await File.ReadAllBytesAsync(path, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return Result<byte[]?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public string UrlFor(string key) => $"{publicBaseUrl.TrimEnd('/')}/{key.TrimStart('/')}";

    /// <summary>
    /// Resolves a key to a full path and requires the result to stay under the
    /// store root; rooted keys and dot-segment keys resolve elsewhere and yield
    /// null. Path.Combine alone is not a defense: a rooted second argument
    /// replaces the root entirely.
    /// </summary>
    private string? Resolve(string key)
    {
        var root = Path.GetFullPath(rootDirectory);
        var candidate = Path.GetFullPath(
            Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
        return candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? candidate
            : null;
    }
}
