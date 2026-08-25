using Azure.Core;
using Azure.Storage.Blobs;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.AzureBlobs;

/// <summary>
/// Object-store body backed by Azure Blob Storage. Asset bytes stay off the
/// request-reply subjects; the bus asset adapter still enforces path safety.
/// </summary>
public sealed class AzureBlobObjectStore : IObjectStore
{
    private readonly BlobContainerClient _container;
    private int _ready;

    public AzureBlobObjectStore(string connectionString, string containerName)
    {
        var options = new BlobClientOptions();
        // Azurite (or a closed laptop lid) should fail polish in seconds, not
        // the SDK default of several exponential minutes.
        options.Retry.Mode = RetryMode.Fixed;
        options.Retry.Delay = TimeSpan.FromMilliseconds(200);
        options.Retry.MaxRetries = 2;
        options.Retry.NetworkTimeout = TimeSpan.FromSeconds(15);
        _container = new BlobServiceClient(connectionString, options).GetBlobContainerClient(containerName);
    }

    public async Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        await EnsureContainer(cancellationToken);
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        await _container.GetBlobClient(key).UploadAsync(stream, overwrite: true, cancellationToken);
    }

    public async Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        await EnsureContainer(cancellationToken);
        var blob = _container.GetBlobClient(key);
        try
        {
            var download = await blob.DownloadContentAsync(cancellationToken);
            return download.Value.Content.ToArray();
        }
        catch (Azure.RequestFailedException error) when (error.Status == 404)
        {
            return null;
        }
    }

    private async Task EnsureContainer(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _ready) == 1)
        {
            return;
        }

        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        Volatile.Write(ref _ready, 1);
    }
}
