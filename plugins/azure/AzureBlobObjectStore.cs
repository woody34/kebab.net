using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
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
        _container = new BlobServiceClient(connectionString).GetBlobContainerClient(containerName);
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

        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        Volatile.Write(ref _ready, 1);
    }
}
