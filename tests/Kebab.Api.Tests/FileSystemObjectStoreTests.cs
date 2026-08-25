using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.FileSystem;

namespace Kebab.Api.Tests;

public sealed class FileSystemObjectStoreTests
{
    [Fact]
    public async Task Filesystem_object_store_round_trips_bytes_and_misses_are_null()
    {
        var root = Directory.CreateTempSubdirectory("kebab-fs-");
        try
        {
            IObjectStore objects = new FileSystemObjectStore(root.FullName);
            var store = new BusAssetStore(objects, "/assets");

            var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);
            Assert.True(stored.IsOk, stored.Error?.Message);
            Assert.Equal("/assets/slug/rev-1/01-list.png", stored.Value);

            var fetched = await store.Get("slug/rev-1/01-list.png");
            Assert.True(fetched.IsOk);
            Assert.Equal(new byte[] { 1, 2, 3 }, fetched.Value);

            var missing = await store.Get("slug/rev-1/absent.png");
            Assert.True(missing.IsOk);
            Assert.Null(missing.Value);

            var refused = await store.Put("../escape.png", [9]);
            Assert.False(refused.IsOk);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
