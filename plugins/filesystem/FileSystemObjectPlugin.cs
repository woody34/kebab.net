using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.FileSystem;

/// <summary>Filesystem object-store plugin. Loaded by id <c>filesystem</c>.</summary>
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
