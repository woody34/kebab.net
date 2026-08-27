using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.MemoryAuth;

var surface = (args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("KEBAB_MEMORY_SURFACE"))
    ?.Trim()
    .ToLowerInvariant();

switch (surface)
{
    case "data":
        await NatsSidecar.RunAsync(bus => new DataConsumer(bus, MemoryStores.Create()));
        break;
    case "objects":
        await NatsSidecar.RunAsync(bus => new ObjectStoreConsumer(bus, new MemoryObjectStore()));
        break;
    case "auth":
        var tokens = Environment.GetEnvironmentVariable("KEBAB_DEV_TOKENS");
        if (string.IsNullOrWhiteSpace(tokens))
        {
            tokens = MemoryAuthAccounts.TokenMap;
        }

        await NatsSidecar.RunAsync(bus =>
            new AuthStoreConsumer(bus, new MemoryAuthVerifier(tokens)));
        break;
    default:
        throw new InvalidOperationException(
            $"Memory sidecar surface must be data, objects, or auth (got {surface ?? "none"}).");
}
