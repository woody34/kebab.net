using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.FileSystem;

/// <summary>
/// Object-store body backed by a directory. Path-safety is enforced here and
/// again on the host before a key goes on the bus.
/// </summary>
public sealed class FileSystemObjectStore(string rootDirectory) : IObjectStore
{
    public async Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        if (!AssetKeys.IsPathSafe(key))
        {
            throw new InvalidOperationException($"Asset key \"{key}\" is not path-safe");
        }

        var path = Resolve(key)
            ?? throw new InvalidOperationException($"Asset key \"{key}\" escapes the asset root");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes.ToArray(), cancellationToken);
    }

    public async Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(path, cancellationToken);
    }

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
