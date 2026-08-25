using System.Net;
using Google;
using Google.Cloud.Storage.V1;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Gcs;

/// <summary>
/// Object-store body backed by GCS (or fake-gcs-server). Asset bytes stay
/// off the request-reply subjects; the bus asset adapter still enforces
/// path safety.
/// </summary>
public sealed class GcsObjectStore : IObjectStore
{
    private readonly StorageClient _client;
    private readonly string _project;
    private readonly string _bucket;
    private int _ready;

    public GcsObjectStore(string project, string bucket, string? endpoint)
    {
        _project = project;
        _bucket = bucket;
        _client = endpoint is null
            ? StorageClient.Create()
            : new StorageClientBuilder
            {
                UnauthenticatedAccess = true,
                BaseUri = StorageApiUri(endpoint),
            }.Build();
    }

    public async Task Put(string key, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        await EnsureBucket(cancellationToken);
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        await _client.UploadObjectAsync(
            _bucket,
            key,
            "application/octet-stream",
            stream,
            cancellationToken: cancellationToken);
    }

    public async Task<ReadOnlyMemory<byte>?> Get(string key, CancellationToken cancellationToken = default)
    {
        await EnsureBucket(cancellationToken);
        using var stream = new MemoryStream();
        try
        {
            await _client.DownloadObjectAsync(_bucket, key, stream, cancellationToken: cancellationToken);
            return stream.ToArray();
        }
        catch (GoogleApiException error) when (error.HttpStatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task EnsureBucket(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _ready) == 1)
        {
            return;
        }

        try
        {
            await _client.GetBucketAsync(_bucket, cancellationToken: cancellationToken);
        }
        catch (GoogleApiException error) when (error.HttpStatusCode == HttpStatusCode.NotFound)
        {
            try
            {
                await _client.CreateBucketAsync(_project, _bucket, cancellationToken: cancellationToken);
            }
            catch (GoogleApiException conflict) when (conflict.HttpStatusCode == HttpStatusCode.Conflict)
            {
                // Another process created the bucket first.
            }
        }

        Volatile.Write(ref _ready, 1);
    }

    internal static string StorageApiUri(string endpoint)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        return trimmed.EndsWith("/storage/v1", StringComparison.OrdinalIgnoreCase)
            ? trimmed + "/"
            : trimmed + "/storage/v1/";
    }
}
