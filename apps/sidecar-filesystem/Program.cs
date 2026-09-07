using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.FileSystem;

await NatsSidecar.RunAsync(bus =>
    new ObjectStoreConsumer(bus, new FileSystemObjectStore(NatsSidecar.Require("KEBAB_ASSET_DIR"))));
