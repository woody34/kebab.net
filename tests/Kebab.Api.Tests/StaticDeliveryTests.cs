using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kebab.Api.Tests;

/// <summary>
/// How the SPA bundle is delivered: what may be cached, for how long, and
/// which encoding goes on the wire.
/// </summary>
public sealed class StaticDeliveryTests : IClassFixture<StaticWebRootFactory>
{
    private readonly StaticWebRootFactory _factory;

    public StaticDeliveryTests(StaticWebRootFactory factory) => _factory = factory;

    /// <summary>
    /// The hash in the name is the invalidation mechanism: different bytes mean
    /// a different URL, so the old one can be kept forever without any way to
    /// serve a reader something stale.
    /// </summary>
    [Fact]
    public async Task A_content_hashed_asset_is_immutable()
    {
        var response = await _factory.CreateClient().GetAsync("/main-ABcd12_-.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "public, max-age=31536000, immutable",
            response.Headers.CacheControl!.ToString());
    }

    /// <summary>
    /// index.html names the hashed files, so caching it is what would pin a
    /// reader to an old build. It is also what the SPA fallback serves, under
    /// whatever route URL the reader typed.
    /// </summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/reviews/some-article-id")]
    public async Task The_shell_always_revalidates(string path)
    {
        var response = await _factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoCache);
    }

    /// <summary>An unhashed name cannot be cached past our tolerance for staleness.</summary>
    [Fact]
    public async Task An_unhashed_asset_expires()
    {
        var response = await _factory.CreateClient().GetAsync("/favicon.ico");

        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl!.MaxAge);
    }

    [Fact]
    public async Task A_reader_who_accepts_brotli_gets_the_precompressed_file()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));

        var response = await client.GetAsync("/main-ABcd12_-.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("br", response.Content.Headers.ContentEncoding);
        // The type and the cache policy follow the name that was asked for, not
        // the .br file that answered it.
        Assert.Equal("text/javascript", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(
            "public, max-age=31536000, immutable",
            response.Headers.CacheControl!.ToString());
        Assert.Contains("Accept-Encoding", response.Headers.Vary);

        using var decoded = new BrotliStream(
            await response.Content.ReadAsStreamAsync(),
            CompressionMode.Decompress);
        using var reader = new StreamReader(decoded);
        Assert.Equal(StaticWebRootFactory.ScriptBody, await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task A_reader_who_refuses_brotli_gets_the_original()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("br", 0));

        var response = await client.GetAsync("/main-ABcd12_-.js");

        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.Equal(StaticWebRootFactory.ScriptBody, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_asset_with_no_precompressed_sibling_is_served_as_is()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));

        var response = await client.GetAsync("/favicon.ico");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    /// <summary>
    /// The encoded copies are an implementation detail of negotiation. Handing
    /// one over directly would be a body whose Content-Encoding nobody set.
    /// </summary>
    [Theory]
    [InlineData("/main-ABcd12_-.js.br")]
    [InlineData("/main-ABcd12_-.js.gz")]
    public async Task An_encoded_file_is_not_addressable(string path)
    {
        var response = await _factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// Nothing behind the session may be stored. Sending no header at all, as
    /// these routes used to, leaves the decision to a heuristic.
    /// </summary>
    [Fact]
    public async Task Api_responses_are_never_stored()
    {
        var response = await _factory.CreateClient("dev-admin").GetAsync("/api/me");

        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("Cookie", response.Headers.Vary);
    }
}

/// <summary>
/// A web root holding one content-hashed script with Brotli and gzip siblings,
/// one unhashed icon with neither, and the SPA shell.
/// </summary>
public sealed class StaticWebRootFactory : WebApplicationFactory<Program>
{
    public const string ScriptBody = "export const hello = 'world';\n";

    private readonly string _root = Directory.CreateTempSubdirectory("kebab-webroot").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        File.WriteAllText(Path.Combine(_root, "index.html"), "<!doctype html><kb-root></kb-root>");
        File.WriteAllText(Path.Combine(_root, "favicon.ico"), "not really an icon");

        var script = Path.Combine(_root, "main-ABcd12_-.js");
        var bytes = Encoding.UTF8.GetBytes(ScriptBody);
        File.WriteAllBytes(script, bytes);
        File.WriteAllBytes($"{script}.br", Compress(bytes, raw => new BrotliStream(raw, CompressionLevel.SmallestSize)));
        File.WriteAllBytes($"{script}.gz", Compress(bytes, raw => new GZipStream(raw, CompressionLevel.SmallestSize)));

        builder.UseWebRoot(_root);
        builder.UseEnvironment("Development");
        KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings());
    }

    /// <summary>Same helper shape as the shared factory: bearer or anonymous.</summary>
    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    private static byte[] Compress(byte[] source, Func<Stream, Stream> encoder)
    {
        using var output = new MemoryStream();
        using (var stream = encoder(output))
        {
            stream.Write(source);
        }

        return output.ToArray();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
