using Kebab.Domain;
using Kebab.Infrastructure.Assets;

namespace Kebab.Api.Tests;

/// <summary>
/// Conformance: the file-system store must be indistinguishable from the
/// in-memory store — round trips, miss semantics, URL shape — and neither may
/// let a key escape its root.
/// </summary>
public sealed class AssetStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"kebab-assets-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Both_stores_round_trip_and_miss_identically()
    {
        await Prove(new InMemoryAssetStore("/assets"));
        await Prove(new FileSystemAssetStore(_root, "/assets"));
    }

    [Theory]
    [InlineData("../escape.png")]
    [InlineData("a/../../escape.png")]
    [InlineData("/etc/passwd")]
    [InlineData("a//b.png")]
    [InlineData("..")]
    [InlineData("a/./b.png")]
    public async Task Both_stores_refuse_a_traversal_key_on_put(string key)
    {
        var memory = await new InMemoryAssetStore("/assets").Put(key, [1]);
        Assert.False(memory.IsOk);

        var disk = await new FileSystemAssetStore(_root, "/assets").Put(key, [1]);
        Assert.False(disk.IsOk);
    }

    [Fact]
    public async Task The_file_store_treats_an_escaping_key_as_not_found_on_get()
    {
        var store = new FileSystemAssetStore(_root, "/assets");
        Assert.True((await store.Put("safe/asset.png", [1, 2, 3])).IsOk);

        var sibling = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_root))!, $"kebab-secret-{Guid.NewGuid():N}");
        File.WriteAllBytes(sibling, [9, 9, 9]);
        try
        {
            var escaped = await store.Get($"../{Path.GetFileName(sibling)}");
            Assert.True(escaped.IsOk);
            Assert.Null(escaped.Value);
        }
        finally
        {
            File.Delete(sibling);
        }
    }

    [Theory]
    [InlineData("/assets", "slug/rev/a.png", "/assets/slug/rev/a.png")]
    [InlineData("/assets/", "slug/rev/a.png", "/assets/slug/rev/a.png")]
    [InlineData("/assets", "/slug/rev/a.png", "/assets/slug/rev/a.png")]
    [InlineData("https://cdn.test/media/", "a.png", "https://cdn.test/media/a.png")]
    public void UrlFor_normalizes_slashes_identically_in_both_stores(string baseUrl, string key, string expected)
    {
        Assert.Equal(expected, new InMemoryAssetStore(baseUrl).UrlFor(key));
        Assert.Equal(expected, new FileSystemAssetStore(_root, baseUrl).UrlFor(key));
    }

    private static async Task Prove(IAssetStore store)
    {
        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);
        Assert.True(stored.IsOk, stored.Error?.Message ?? "put failed");
        Assert.Equal("/assets/slug/rev-1/01-list.png", stored.Value);

        var fetched = await store.Get("slug/rev-1/01-list.png");
        Assert.True(fetched.IsOk);
        Assert.Equal(new byte[] { 1, 2, 3 }, fetched.Value);

        var missing = await store.Get("slug/rev-1/absent.png");
        Assert.True(missing.IsOk);
        Assert.Null(missing.Value);
    }
}
