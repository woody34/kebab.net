using Kebab.Domain;
using SkiaSharp;

namespace Kebab.Infrastructure.Images;

/// <summary>
/// SkiaSharp-backed codec. Every entry point is defensive: the bytes come from
/// an upload, so "not an image" and "an image big enough to exhaust memory" are
/// both ordinary inputs rather than exceptional ones.
/// </summary>
public sealed class SkiaImageCodec : IImageCodec
{
    /// <summary>
    /// Refuse to decode beyond this many pixels. A 20k x 20k PNG compresses to
    /// a few hundred KB on the wire and expands to 1.6 GB in memory; that is a
    /// denial of service, not a screenshot.
    /// </summary>
    private const long MaxSourcePixels = 80_000_000;

    public ImageSize? Measure(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return null;
        }

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return null;
        }

        var info = codec.Info;
        return info.Width > 0 && info.Height > 0
            ? new ImageSize(info.Width, info.Height)
            : null;
    }

    public byte[]? Encode(byte[] source, int targetWidth, ImageFormat format, int quality)
    {
        if (source.Length == 0 || targetWidth <= 0)
        {
            return null;
        }

        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return null;
        }

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0)
        {
            return null;
        }

        if ((long)info.Width * info.Height > MaxSourcePixels)
        {
            return null;
        }

        // Upscaling spends bytes to add nothing; the caller serves the original.
        if (targetWidth >= info.Width)
        {
            return null;
        }

        using var original = SKBitmap.Decode(codec);
        if (original is null)
        {
            return null;
        }

        var targetHeight = Math.Max(1, (int)Math.Round(info.Height * (double)targetWidth / info.Width));
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
        using var resized = original.Resize(new SKImageInfo(targetWidth, targetHeight), sampling);
        if (resized is null)
        {
            return null;
        }

        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SkiaFormat(format), Clamp(quality));
        return encoded?.ToArray();
    }

    private static SKEncodedImageFormat SkiaFormat(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
        ImageFormat.Png => SKEncodedImageFormat.Png,
        _ => SKEncodedImageFormat.Webp,
    };

    private static int Clamp(int quality) => Math.Clamp(quality, 1, 100);
}
