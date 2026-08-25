using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Memory;

namespace Kebab.Api.Tests;

internal static class BusHarness
{
    public static (LoopbackMessageBus Bus, DataConsumer Consumer) StartMemory()
    {
        var bus = new LoopbackMessageBus();
        return (bus, Bind(bus, MemoryStores()));
    }

    public static DataConsumer Bind(IMessageBus bus, DataStores stores) => new(bus, stores);

    public static DataStores MemoryStores() => Kebab.Infrastructure.Memory.MemoryStores.Create();
}
