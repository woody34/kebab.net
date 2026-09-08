using System.Collections.Concurrent;
using Kebab.Domain;

namespace Kebab.Api;

/// <summary>
/// Read-through cache of resized, re-encoded images, stored beside the
/// originals in the same <see cref="IAssetStore"/>. Encoding a 3 MB screenshot
/// costs real CPU, and the reader asks for the same handful of widths on every
/// page view, so the work is done once per (bytes, width, quality, format).
/// </summary>
internal sealed class DerivativeCache(IAssetStore store, IImageCodec codec)
{
    /// <summary>
    /// Concurrent misses for one derivative share a single encode. Without
    /// this, a cold article with four screenshots opened by twenty readers is
    /// eighty simultaneous decodes of multi-megapixel PNGs.
    /// </summary>
    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]?>>> inFlight = new(StringComparer.Ordinal);

    /// <summary>
    /// Null means "serve the original": the source is not a raster image this
    /// codec handles, or it already is the requested format at no larger a
    /// size than asked for.
    /// </summary>
    public async Task<byte[]?> Get(
        ImageTransform transform,
        byte[] source,
        CancellationToken cancellation)
    {
        var key = transform.CacheKey(source);
        var cached = await store.Get(key, cancellation);
        if (cached.IsOk && cached.Value is { } hit)
        {
            return hit;
        }

        var work = inFlight.GetOrAdd(
            key,
            _ => new Lazy<Task<byte[]?>>(() => Encode(key, transform, source)));
        try
        {
            return await work.Value;
        }
        finally
        {
            inFlight.TryRemove(key, out _);
        }
    }

    private async Task<byte[]?> Encode(string key, ImageTransform transform, byte[] source)
    {
        // Encoding is CPU-bound and can take hundreds of milliseconds on a
        // large screenshot; keep it off the request's thread.
        var encoded = await Task.Run(
            () => codec.Encode(source, transform.Width, transform.Format, transform.Quality));
        if (encoded is null)
        {
            return null;
        }

        // A store that refuses the write is not worth failing the request over —
        // the reader still gets a correct image, just at the cost of re-encoding
        // next time.
        _ = await store.Put(key, encoded);
        return encoded;
    }
}
