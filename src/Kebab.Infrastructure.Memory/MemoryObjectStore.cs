using System.Collections.Concurrent;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Memory;

public sealed class MemoryObjectStore : IObjectStore
{
    private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

    public Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        _objects[key] = bytes.ToArray();
        return Task.CompletedTask;
    }

    public Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        if (_objects.TryGetValue(key, out var stored))
        {
            return Task.FromResult<ReadOnlyMemory<byte>?>(stored);
        }

        return Task.FromResult<ReadOnlyMemory<byte>?>(null);
    }
}
