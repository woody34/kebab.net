using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.AzureBlobs;

/// <summary>Azure Blob object-store plugin. Loaded by id <c>azure</c>, never named by the host.</summary>
public sealed class AzureBlobObjectPlugin : IObjectPlugin
{
    public string Id => "azure";

    public IObjectStore Create(PluginContext context)
    {
        var connection = context.Get("KEBAB_AZURE_BLOB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Object plugin 'azure' requires KEBAB_AZURE_BLOB_CONNECTION.");
        var container = context.Get("KEBAB_AZURE_BLOB_CONTAINER") ?? "kebab-assets";
        return new AzureBlobObjectStore(connection, container);
    }
}
