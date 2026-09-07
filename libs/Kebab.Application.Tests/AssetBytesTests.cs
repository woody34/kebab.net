using System.Text;
using Kebab.Application;

namespace Kebab.Application.Tests;

public sealed class AssetBytesTests
{
    [Fact]
    public void A_png_signature_matches_png_and_nothing_else()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        Assert.True(AssetBytes.MatchesDeclaredType(png, ".png"));
        Assert.False(AssetBytes.MatchesDeclaredType(png, ".jpg"));
        Assert.False(AssetBytes.MatchesDeclaredType(png, ".svg"));
    }

    [Fact]
    public void Html_disguised_as_png_is_refused()
    {
        var html = "<html><script>alert(1)</script></html>"u8.ToArray();
        Assert.False(AssetBytes.MatchesDeclaredType(html, ".png"));
        Assert.False(AssetBytes.MatchesDeclaredType(html, ".jpg"));
        Assert.False(AssetBytes.MatchesDeclaredType(html, ".webp"));
    }

    [Fact]
    public void A_plain_svg_logo_is_accepted()
    {
        var svg = Encoding.UTF8.GetBytes(
            """<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"></svg>""");
        Assert.True(AssetBytes.MatchesDeclaredType(svg, ".svg"));
    }

    [Fact]
    public void An_svg_with_a_script_or_handler_is_refused()
    {
        Assert.False(AssetBytes.MatchesDeclaredType(
            Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>"""),
            ".svg"));
        Assert.False(AssetBytes.MatchesDeclaredType(
            Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"></svg>"""),
            ".svg"));
        Assert.False(AssetBytes.MatchesDeclaredType(
            Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg"><a href="https://evil.example"></a></svg>"""),
            ".svg"));
    }

    [Fact]
    public void An_unknown_extension_is_never_trusted()
    {
        Assert.False(AssetBytes.MatchesDeclaredType("hello"u8.ToArray(), ".html"));
        Assert.False(AssetBytes.MatchesDeclaredType("hello"u8.ToArray(), ".js"));
        Assert.Equal("application/octet-stream", AssetFiles.ContentTypeFor("payload.html"));
        Assert.Equal("application/octet-stream", AssetFiles.ContentTypeFor("payload.js"));
        Assert.Equal("image/svg+xml", AssetFiles.ContentTypeFor("branding/logo.svg"));
    }
}
