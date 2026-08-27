using System.Text;
using System.Text.RegularExpressions;

namespace Kebab.Application;

/// <summary>
/// Magic-byte and SVG-safety checks so an upload's contents must match the
/// extension the caller declared. Extension-only checks let a <c>.png</c>
/// carry HTML that a browser would sniff into a document.
/// </summary>
public static class AssetBytes
{
    private static readonly TimeSpan SvgScanBudget = TimeSpan.FromMilliseconds(50);

    public static bool MatchesDeclaredType(ReadOnlySpan<byte> bytes, string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".png" => IsPng(bytes),
            ".jpg" or ".jpeg" => IsJpeg(bytes),
            ".webp" => IsWebp(bytes),
            ".gif" => IsGif(bytes),
            ".svg" => IsSafeSvg(bytes),
            _ => false,
        };

    public static bool IsPng(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8
        && bytes[0] == 0x89
        && bytes[1] == 0x50
        && bytes[2] == 0x4E
        && bytes[3] == 0x47
        && bytes[4] == 0x0D
        && bytes[5] == 0x0A
        && bytes[6] == 0x1A
        && bytes[7] == 0x0A;

    public static bool IsJpeg(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;

    public static bool IsWebp(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 12
        && bytes[0] == (byte)'R'
        && bytes[1] == (byte)'I'
        && bytes[2] == (byte)'F'
        && bytes[3] == (byte)'F'
        && bytes[8] == (byte)'W'
        && bytes[9] == (byte)'E'
        && bytes[10] == (byte)'B'
        && bytes[11] == (byte)'P';

    public static bool IsGif(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 6
        && bytes[0] == (byte)'G'
        && bytes[1] == (byte)'I'
        && bytes[2] == (byte)'F'
        && bytes[3] == (byte)'8'
        && (bytes[4] == (byte)'7' || bytes[4] == (byte)'9')
        && bytes[5] == (byte)'a';

    /// <summary>
    /// SVG is XML, so magic bytes are not enough: a logo served as
    /// <c>image/svg+xml</c> becomes scriptable if the file is opened as a
    /// document. Reject anything that is not a plain SVG graphic.
    /// </summary>
    public static bool IsSafeSvg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(bytes);
        var trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.Length == 0)
        {
            return false;
        }

        var looksLikeSvg = trimmed.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
                && trimmed.Contains("<svg", StringComparison.OrdinalIgnoreCase));
        if (!looksLikeSvg)
        {
            return false;
        }

        if (ContainsIgnoreCase(trimmed, "<script")
            || ContainsIgnoreCase(trimmed, "javascript:")
            || ContainsIgnoreCase(trimmed, "<foreignobject")
            || ContainsIgnoreCase(trimmed, "<iframe")
            || ContainsIgnoreCase(trimmed, "<embed")
            || ContainsIgnoreCase(trimmed, "<object")
            || ContainsIgnoreCase(trimmed, "data:text/html")
            || ContainsIgnoreCase(trimmed, "data:image/svg"))
        {
            return false;
        }

        return !HasEventHandler(trimmed) && !HasExternalHref(trimmed);
    }

    private static bool ContainsIgnoreCase(string haystack, string needle) =>
        haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static bool HasEventHandler(string svg)
    {
        try
        {
            return Regex.IsMatch(
                svg,
                @"\bon[a-z]+\s*=",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                SvgScanBudget);
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    private static bool HasExternalHref(string svg)
    {
        try
        {
            return Regex.IsMatch(
                svg,
                @"\b(?:xlink:)?href\s*=\s*['""](?!#)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                SvgScanBudget);
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }
}
