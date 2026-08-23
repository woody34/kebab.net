using Kebab.Infrastructure.Assets;

namespace Kebab.Infrastructure.Bus;

public sealed class MemoryObjectPlugin : IObjectPlugin
{
    public string Id => "memory";

    public IObjectStore Create(PluginContext context) => new MemoryObjectStore();
}

public sealed class FileSystemObjectPlugin : IObjectPlugin
{
    public string Id => "filesystem";

    public IObjectStore Create(PluginContext context)
    {
        var directory = context.Get("KEBAB_ASSET_DIR")
            ?? throw new InvalidOperationException(
                "Object plugin 'filesystem' requires KEBAB_ASSET_DIR.");
        var assetBase = context.Get("KEBAB_ASSET_BASE_URL") ?? "/assets";
        return new AssetStoreObjectStore(new FileSystemAssetStore(directory, assetBase));
    }
}
