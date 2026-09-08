using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Kebab.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Kebab.Api.Tests;

public sealed class AssetHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public AssetHttpTests(KebabWebFactory factory) => _factory = factory;

    // Encoded slashes keep the dot segments out of the client's own URI
    // normalization, so the traversal key genuinely reaches the asset route.
    [Theory]
    [InlineData("/assets/..%2Fappsettings.json")]
    [InlineData("/assets/..%2F..%2Fetc%2Fpasswd")]
    [InlineData("/assets/a%2F%2e%2e%2F%2e%2e%2Fetc%2Fpasswd")]
    [InlineData("/assets//etc/passwd")]
    public async Task A_traversal_key_is_not_found(string path)
    {
        var response = await (await _factory.CreateReaderClient()).GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_missing_asset_is_not_found()
    {
        var response = await (await _factory.CreateReaderClient()).GetAsync("/assets/nope/absent.png");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_served_asset_carries_its_real_content_type()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("content-type/pixel.png", [137, 80, 78, 71])).IsOk);
        Assert.True((await store.Put("content-type/data.json", "{}"u8.ToArray())).IsOk);
        Assert.True((await store.Put("content-type/blob.unknownext", [1])).IsOk);

        var client = await _factory.CreateReaderClient();
        var png = await client.GetAsync("/assets/content-type/pixel.png");
        Assert.Equal("image/png", png.Content.Headers.ContentType?.MediaType);

        var json = await client.GetAsync("/assets/content-type/data.json");
        Assert.Equal("application/json", json.Content.Headers.ContentType?.MediaType);

        var unknown = await client.GetAsync("/assets/content-type/blob.unknownext");
        Assert.Equal("application/octet-stream", unknown.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Html_and_javascript_assets_are_served_as_opaque_bytes()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("content-type/page.html", "<script>alert(1)</script>"u8.ToArray())).IsOk);
        Assert.True((await store.Put("content-type/run.js", "alert(1)"u8.ToArray())).IsOk);

        var client = await _factory.CreateReaderClient();
        var html = await client.GetAsync("/assets/content-type/page.html");
        Assert.Equal(HttpStatusCode.OK, html.StatusCode);
        Assert.Equal("application/octet-stream", html.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", html.Headers.GetValues("X-Content-Type-Options").Single());

        var js = await client.GetAsync("/assets/content-type/run.js");
        Assert.Equal("application/octet-stream", js.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task An_svg_asset_gets_a_sandbox_content_security_policy()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"></svg>"""u8.ToArray();
        Assert.True((await store.Put("branding/logo.svg", svg)).IsOk);

        var response = await (await _factory.CreateReaderClient()).GetAsync("/assets/branding/logo.svg");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("sandbox", csp, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("no-cache", response.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);
    }


    [Fact]
    public async Task A_range_request_returns_the_requested_bytes_so_a_walkthrough_can_seek()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var payload = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        Assert.True((await store.Put("range/walk.mp4", payload)).IsOk);

        var request = new HttpRequestMessage(HttpMethod.Get, "/assets/range/walk.mp4");
        request.Headers.Range = new RangeHeaderValue(10, 19);
        var response = await (await _factory.CreateReaderClient()).SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Contains("bytes", response.Headers.AcceptRanges.ToString());
        var body = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(payload[10..20], body);
    }

    /// <summary>
    /// A 6x4 PNG. Small enough to keep the test fast, wide enough that a 360px
    /// request is genuinely an upscale and has to be refused.
    /// </summary>
    private static byte[] TinyPng() =>
        Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAYAAAAECAYAAACtBE5DAAAAF0lEQVQI12P8z8"
            + "Dwn4EIwESMolGFxCkEAFqHAgVzn9WQAAAAAElFTkSuQmCC");

    /// <summary>
    /// A decodable 6x4 PNG (TinyPng above carries only a header, which is what
    /// the "cannot decode" tests want). Narrower than every derivative width.
    /// </summary>
    private static byte[] SmallPng()
    {
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(6, 4));
        surface.Canvas.Clear(new SkiaSharp.SKColor(200, 40, 40));
        using var image = surface.Snapshot();
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A 2000x40 PNG: wide enough that 360 and 720 are real resizes.</summary>
    private static byte[] WidePng()
    {
        // Encoding one here rather than checking a fixture in: the codec under
        // test is the same one that would have produced the fixture.
        var codec = new Kebab.Infrastructure.Images.SkiaImageCodec();
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(2000, 40));
        surface.Canvas.Clear(new SkiaSharp.SKColor(20, 60, 120));
        using var image = surface.Snapshot();
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        _ = codec;
        return data.ToArray();
    }

    [Fact]
    public async Task An_untransformed_request_still_serves_the_stored_bytes()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var png = WidePng();
        Assert.True((await store.Put("resize/plain.png", png)).IsOk);

        var response = await (await _factory.CreateReaderClient()).GetAsync("/assets/resize/plain.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_width_request_returns_a_smaller_webp_when_the_client_accepts_one()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var png = WidePng();
        Assert.True((await store.Put("resize/wide.png", png)).IsOk);

        var request = new HttpRequestMessage(HttpMethod.Get, "/assets/resize/wide.png?w=360&f=auto");
        request.Headers.Accept.ParseAdd("image/webp,image/png,*/*");
        var response = await (await _factory.CreateReaderClient()).SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Accept", response.Headers.Vary, StringComparer.OrdinalIgnoreCase);
        var body = await response.Content.ReadAsByteArrayAsync();
        Assert.True(body.Length < png.Length, "the derivative should be smaller than the source");
    }

    [Fact]
    public async Task Format_negotiation_falls_back_to_jpeg_for_a_client_that_wants_no_webp()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("resize/negotiated.png", WidePng())).IsOk);

        var request = new HttpRequestMessage(HttpMethod.Get, "/assets/resize/negotiated.png?w=360");
        request.Headers.Accept.ParseAdd("image/png,*/*");
        var response = await (await _factory.CreateReaderClient()).SendAsync(request);

        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("?w=717")]
    [InlineData("?w=abc")]
    [InlineData("?f=webp")]
    [InlineData("?w=360&f=tiff")]
    [InlineData("?w=360&q=99")]
    public async Task An_unsupported_transform_is_refused_rather_than_ignored(string query)
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("resize/refused.png", WidePng())).IsOk);

        var response = await (await _factory.CreateReaderClient()).GetAsync($"/assets/resize/refused.png{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_request_wider_than_the_source_is_transcoded_at_its_own_size_rather_than_upscaled()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var png = SmallPng();
        Assert.True((await store.Put("resize/small.png", png)).IsOk);

        var request = new HttpRequestMessage(HttpMethod.Get, "/assets/resize/small.png?w=2160&f=auto");
        request.Headers.Accept.ParseAdd("image/webp,*/*");
        var response = await (await _factory.CreateReaderClient()).SendAsync(request);

        // The reader asked for the widest derivative of a 6x4 PNG: no upscale,
        // but still the compressed format the browser negotiated.
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        var size = new Kebab.Infrastructure.Images.SkiaImageCodec()
            .Measure(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(new Kebab.Domain.ImageSize(6, 4), size);
    }

    [Fact]
    public async Task A_request_wider_than_the_source_in_its_own_format_serves_the_original()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var png = SmallPng();
        Assert.True((await store.Put("resize/small-png.png", png)).IsOk);

        var response = await (await _factory.CreateReaderClient()).GetAsync("/assets/resize/small-png.png?w=2160&f=png");

        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task An_svg_is_never_rasterised_by_a_width_request()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="9" height="9"></svg>"""u8.ToArray();
        Assert.True((await store.Put("resize/vector.svg", svg)).IsOk);

        var response = await (await _factory.CreateReaderClient()).GetAsync("/assets/resize/vector.svg?w=360&f=auto");
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(svg, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task The_derivative_cache_is_not_addressable_from_the_public_route()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("derived/deadbeef/720-75-webp.webp", [1, 2, 3])).IsOk);

        var response = await (await _factory.CreateReaderClient())
            .GetAsync("/assets/derived/deadbeef/720-75-webp.webp");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_second_request_for_one_derivative_is_served_from_the_cache()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("resize/cached.png", WidePng())).IsOk);

        var client = await _factory.CreateReaderClient();
        var first = await client.GetAsync("/assets/resize/cached.png?w=360&f=webp");
        var second = await client.GetAsync("/assets/resize/cached.png?w=360&f=webp");

        Assert.Equal(
            await first.Content.ReadAsByteArrayAsync(),
            await second.Content.ReadAsByteArrayAsync());
        Assert.Equal(first.Headers.ETag, second.Headers.ETag);
    }

    [Fact]
    public async Task An_unknown_api_route_is_a_json_404_not_the_spa_shell()
    {
        var response = await _factory.CreateClient("dev-reader").GetAsync("/api/definitely/not/a/route");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Not found", body!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_file_backed_store_refuses_a_url_encoded_escape_to_a_real_file()
    {
        using var factory = new FileBackedAssetFactory();
        var bait = Path.Combine(Path.GetDirectoryName(factory.AssetRoot)!, $"bait-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(bait, "secret");
        try
        {
            var store = factory.Services.GetRequiredService<IAssetStore>();
            Assert.True((await store.Put("real/asset.png", [1, 2, 3])).IsOk);

            var client = factory.CreateClient();
            var signedIn = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email = "rhea@kebab.local", password = "reader" });
            signedIn.EnsureSuccessStatusCode();
            var served = await client.GetAsync("/assets/real/asset.png");
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);

            var escaped = await client.GetAsync($"/assets/..%2F{Path.GetFileName(bait)}");
            Assert.Equal(HttpStatusCode.NotFound, escaped.StatusCode);
        }
        finally
        {
            File.Delete(bait);
        }
    }
}

/// <summary>Hermetic host whose asset store writes to a scratch directory.</summary>
public sealed class FileBackedAssetFactory : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
{
    public FileBackedAssetFactory() => Directory.CreateDirectory(AssetRoot);

    public string AssetRoot { get; } =
        Path.Combine(Path.GetTempPath(), $"kebab-http-assets-{Guid.NewGuid():N}", "store");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_ASSET_DIR"] = AssetRoot;
        KebabWebFactory.Harden(builder, settings);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        var parent = Path.GetDirectoryName(AssetRoot)!;
        if (Directory.Exists(parent))
        {
            Directory.Delete(parent, recursive: true);
        }
    }
}
