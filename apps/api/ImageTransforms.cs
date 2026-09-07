using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Kebab.Domain;
using Microsoft.Extensions.Primitives;

namespace Kebab.Api;

/// <summary>
/// A validated <c>/assets</c> transform request: `?w=`, `?f=`, `?q=`.
/// </summary>
internal sealed record ImageTransform(int Width, ImageFormat Format, int Quality, bool Negotiated)
{
    /// <summary>
    /// Widths are an allowlist, not a range. A free-form width lets one caller
    /// mint unlimited distinct cache entries for a single source image, which
    /// is a disk-filling attack dressed as a resize. These cover the layouts
    /// the reader actually renders at, 1x and 2x.
    /// </summary>
    private static readonly int[] Widths = [360, 720, 1080, 1440, 2160];

    /// <summary>Same reasoning as widths, plus: nobody needs 73 vs 72.</summary>
    private static readonly int[] Qualities = [50, 65, 75, 85];

    private const int DefaultQuality = 75;

    public string Extension => Format switch
    {
        ImageFormat.Jpeg => "jpg",
        ImageFormat.Png => "png",
        _ => "webp",
    };

    public string ContentType => Format switch
    {
        ImageFormat.Jpeg => "image/jpeg",
        ImageFormat.Png => "image/png",
        _ => "image/webp",
    };

    /// <summary>
    /// Returns false with no error when the request asks for no transform at
    /// all, and false with an error when it asks for one we refuse to serve.
    /// Unknown values are rejected rather than ignored: silently serving a
    /// 2160px original to someone who asked for 360 is the bug this endpoint
    /// exists to prevent, and it would be invisible.
    /// </summary>
    public static bool TryParse(
        IQueryCollection query,
        StringValues accept,
        [NotNullWhen(true)] out ImageTransform? transform,
        out string? error)
    {
        transform = null;
        error = null;

        var rawWidth = query["w"].ToString();
        var rawFormat = query["f"].ToString();
        var rawQuality = query["q"].ToString();
        if (rawWidth.Length == 0 && rawFormat.Length == 0 && rawQuality.Length == 0)
        {
            return false;
        }

        if (!int.TryParse(rawWidth, out var width) || !Widths.Contains(width))
        {
            error = $"Unsupported width. Use one of: {string.Join(", ", Widths)}.";
            return false;
        }

        var quality = DefaultQuality;
        if (rawQuality.Length > 0
            && (!int.TryParse(rawQuality, out quality) || !Qualities.Contains(quality)))
        {
            error = $"Unsupported quality. Use one of: {string.Join(", ", Qualities)}.";
            return false;
        }

        var negotiated = rawFormat.Length == 0
            || rawFormat.Equals("auto", StringComparison.OrdinalIgnoreCase);
        ImageFormat format;
        if (negotiated)
        {
            format = PrefersWebp(accept) ? ImageFormat.Webp : ImageFormat.Jpeg;
        }
        else if (rawFormat.Equals("webp", StringComparison.OrdinalIgnoreCase))
        {
            format = ImageFormat.Webp;
        }
        else if (rawFormat.Equals("jpeg", StringComparison.OrdinalIgnoreCase)
            || rawFormat.Equals("jpg", StringComparison.OrdinalIgnoreCase))
        {
            format = ImageFormat.Jpeg;
        }
        else if (rawFormat.Equals("png", StringComparison.OrdinalIgnoreCase))
        {
            format = ImageFormat.Png;
        }
        else
        {
            error = "Unsupported format. Use auto, webp, jpeg, or png.";
            return false;
        }

        transform = new ImageTransform(width, format, quality, negotiated);
        return true;
    }

    private static bool PrefersWebp(StringValues accept) =>
        accept.Any(value => value?.Contains("image/webp", StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>
    /// Keyed by the source's content digest rather than its asset key, so a
    /// re-ingest that changes the bytes misses naturally and one that does not
    /// reuses the work. Stays inside <c>AssetKeys.IsPathSafe</c>'s charset.
    /// </summary>
    public string CacheKey(byte[] source) =>
        $"{DerivativePrefix}/{Convert.ToHexStringLower(SHA256.HashData(source))}"
        + $"/{Width}-{Quality}-{Extension}.{Extension}";

    /// <summary>
    /// Derivative keys live in the same store as real assets, so the public
    /// route has to refuse this prefix or the cache becomes enumerable.
    /// </summary>
    public const string DerivativePrefix = "derived";
}
