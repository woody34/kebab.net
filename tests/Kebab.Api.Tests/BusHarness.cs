using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Memory;

namespace Kebab.Api.Tests;

internal static class BusHarness
{
    public static (LoopbackMessageBus Bus, DataPlugin Plugin) StartMemory()
    {
        var bus = new LoopbackMessageBus();
        return (bus, Bind(bus, MemoryStores()));
    }

    public static DataPlugin Bind(IMessageBus bus, DataStores stores) => new(bus, stores);

    public static DataStores MemoryStores() => Kebab.Infrastructure.Memory.MemoryStores.Create();
}
