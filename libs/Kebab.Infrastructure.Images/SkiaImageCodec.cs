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

        // Upscaling spends bytes to add nothing, so a request at or beyond the
        // source width is served at the source's own size. It is still
        // re-encoded into the requested format (a 1280px PNG asked for as a
        // 2160px WebP comes back as a 1280px WebP); only when the stored bytes
        // already are that format does the caller serve them unchanged.
        var width = Math.Min(targetWidth, info.Width);
        if (width == info.Width && SkiaFormat(format) == codec.EncodedFormat)
        {
            return null;
        }

        // Decode into a plain 8-bit RGBA surface. Left to its own devices Skia
        // keeps the source's colour type, and palette or 1-bit PNGs (common for
        // screenshots) then fail to decode at all.
        var surface = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var original = SKBitmap.Decode(codec, surface) ?? SKBitmap.Decode(codec);
        if (original is null)
        {
            return null;
        }

        SKBitmap? resized = null;
        try
        {
            var bitmap = original;
            if (width < info.Width)
            {
                var height = Math.Max(1, (int)Math.Round(info.Height * (double)width / info.Width));
                var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
                resized = original.Resize(new SKImageInfo(width, height), sampling);
                if (resized is null)
                {
                    return null;
                }

                bitmap = resized;
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SkiaFormat(format), Clamp(quality));
            return encoded?.ToArray();
        }
        finally
        {
            resized?.Dispose();
        }
    }

    private static SKEncodedImageFormat SkiaFormat(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
        ImageFormat.Png => SKEncodedImageFormat.Png,
        _ => SKEncodedImageFormat.Webp,
    };

    private static int Clamp(int quality) => Math.Clamp(quality, 1, 100);
}
