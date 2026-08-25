using Kebab.Infrastructure.AzureBlobs;
using Kebab.Infrastructure.Bus;

var connection = NatsSidecar.Require("KEBAB_AZURE_BLOB_CONNECTION");
var container = Environment.GetEnvironmentVariable("KEBAB_AZURE_BLOB_CONTAINER");
if (string.IsNullOrWhiteSpace(container))
{
    container = "kebab-assets";
}

await NatsSidecar.RunAsync(bus =>
    new ObjectStoreConsumer(bus, new AzureBlobObjectStore(connection, container)));
