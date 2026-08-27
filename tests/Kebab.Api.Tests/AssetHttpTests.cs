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
        var response = await _factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_missing_asset_is_not_found()
    {
        var response = await _factory.CreateClient().GetAsync("/assets/nope/absent.png");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_served_asset_carries_its_real_content_type()
    {
        var store = _factory.Services.GetRequiredService<IAssetStore>();
        Assert.True((await store.Put("content-type/pixel.png", [137, 80, 78, 71])).IsOk);
        Assert.True((await store.Put("content-type/data.json", "{}"u8.ToArray())).IsOk);
        Assert.True((await store.Put("content-type/blob.unknownext", [1])).IsOk);

        var client = _factory.CreateClient();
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

        var client = _factory.CreateClient();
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

        var response = await _factory.CreateClient().GetAsync("/assets/branding/logo.svg");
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
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Contains("bytes", response.Headers.AcceptRanges.ToString());
        var body = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(payload[10..20], body);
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
