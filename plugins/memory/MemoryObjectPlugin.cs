using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Memory;

/// <summary>In-process memory object-store plugin. Loaded by id <c>memory</c>.</summary>
public sealed class MemoryObjectPlugin : IObjectPlugin
{
    public string Id => "memory";

    public IObjectStore Create(PluginContext context) => new MemoryObjectStore();
}
