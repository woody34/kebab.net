namespace Kebab.Domain;

/// <summary>Intrinsic pixel dimensions of a decoded raster image.</summary>
public readonly record struct ImageSize(int Width, int Height);

public enum ImageFormat
{
    Jpeg,
    Png,
    Webp,
}

/// <summary>
/// Decodes and re-encodes raster media. Kept as a port so the codec, which is
/// the one dependency in this solution with a native payload and a licence to
/// think about, stays out of the domain and the transport layer.
/// </summary>
public interface IImageCodec
{
    /// <summary>
    /// Intrinsic size, or null when the bytes are not a raster image this codec
    /// understands (SVG, a video, a corrupt upload).
    /// </summary>
    ImageSize? Measure(byte[] bytes);

    /// <summary>
    /// Re-encode to <paramref name="targetWidth"/>, preserving aspect ratio.
    /// Never upscales: a request wider than the source is encoded at the
    /// source's own width, in the requested format. Returns null when the
    /// stored bytes already are that result (same format, no resize) so the
    /// caller serves the original, and for anything that cannot be decoded.
    /// </summary>
    byte[]? Encode(byte[] source, int targetWidth, ImageFormat format, int quality);
}
