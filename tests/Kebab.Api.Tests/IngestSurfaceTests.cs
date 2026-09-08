using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Kebab.Api;
using Kebab.TestSupport;

namespace Kebab.Api.Tests;

public sealed class IngestSurfaceTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public IngestSurfaceTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Ingest_accepts_multipart_and_x_zip_compressed()
    {
        var zip = ZipBuilder.CaptureZip("from-multipart");
        using var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(zip);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        multipart.Add(file, "file", "capture.zip");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest") { Content = multipart };
        var response = await _factory.CreateClient("dev-ingest-token").SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var second = await PostZip(ZipBuilder.CaptureZip("from-x-zip"), contentType: "application/x-zip-compressed");
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task A_replayed_source_run_is_deduped_and_an_identical_recapture_is_no_change()
    {
        var first = await PostCapture("idempotent-run", "run-1", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.True(first.Body!["created"]!.GetValue<bool>());

        var replay = await PostCapture("idempotent-run", "run-1", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.OK, replay.Status);
        Assert.True(replay.Body!["deduped"]!.GetValue<bool>());
        Assert.Equal(first.Body["revisionId"]!.GetValue<string>(), replay.Body["revisionId"]!.GetValue<string>());

        var unchanged = await PostCapture("idempotent-run", "run-2", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.OK, unchanged.Status);
        Assert.True(unchanged.Body!["noChange"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_material_change_supersedes_the_open_head()
    {
        var first = await PostCapture("supersede-http", "run-1", "First overview.", [1]);
        var second = await PostCapture("supersede-http", "run-2", "Changed overview.", [1]);
        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.False(second.Body!["created"]!.GetValue<bool>());
        Assert.False(second.Body["deduped"]!.GetValue<bool>());
        Assert.False(second.Body["noChange"]!.GetValue<bool>());
        Assert.NotEqual(first.Body!["revisionId"]!.GetValue<string>(), second.Body["revisionId"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_declared_body_over_the_cap_is_refused_as_too_large()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Content.Headers.ContentLength = IngestLimits.MaxRequestBytes + 1;
        var response = await _factory.CreateClient("dev-ingest-token").SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_chunked_body_with_no_declared_length_is_refused_at_the_cap()
    {
        // ContentLength is null here — the guard must catch the overrun during
        // the read, not from the (absent) header.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StreamContent(new ZeroStream(IngestLimits.MaxRequestBytes + 1)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var response = await _factory.CreateClient("dev-ingest-token").SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_with_too_many_entries_is_refused_before_it_is_kept()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            ZipBuilder.Write(archive, "steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("too-many-entries")));
            for (var index = 0; index < IngestLimits.MaxEntries; index++)
            {
                ZipBuilder.Write(archive, $"pad-{index}.bin", [1]);
            }
        }

        var response = await PostZip(zip.ToArray());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_with_exactly_the_entry_cap_is_accepted()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            ZipBuilder.Write(archive, "steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("exactly-max-entries")));
            ZipBuilder.Write(archive, "01-list.png", [1, 2, 3]);
            for (var index = 0; index < IngestLimits.MaxEntries - 2; index++)
            {
                ZipBuilder.Write(archive, $"pad-{index}.bin", [1]);
            }
        }

        var response = await PostZip(zip.ToArray());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_entry_of_exactly_the_entry_byte_cap_is_accepted()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            ZipBuilder.Write(archive, "steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("exactly-max-entry-bytes")));
            ZipBuilder.Write(archive, "01-list.png", [1, 2, 3]);
            var atLimit = archive.CreateEntry("at-limit.bin");
            using var stream = atLimit.Open();
            stream.Write(new byte[checked((int)IngestLimits.MaxEntryBytes)]);
        }

        var response = await PostZip(zip.ToArray());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_declared_zip_total_over_the_cap_is_refused_before_inflate()
    {
        var bytes = RawZip.WithEntries(
            RawZip.Stored("a.bin", declaredUncompressed: IngestLimits.MaxEntryBytes),
            RawZip.Stored("b.bin", declaredUncompressed: IngestLimits.MaxEntryBytes),
            RawZip.Stored("c.bin", declaredUncompressed: IngestLimits.MaxEntryBytes),
            RawZip.Stored("d.bin", declaredUncompressed: IngestLimits.MaxEntryBytes),
            RawZip.Stored("e.bin", declaredUncompressed: 1));
        var response = await PostZip(bytes);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_verification_body_over_the_cap_is_refused_as_too_large()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/verification")
        {
            Content = JsonContent.Create(new { runId = "run-1", results = new[] { new { slug = "x", outcome = "passed" } } }),
        };
        request.Content.Headers.ContentLength = IngestLimits.MaxVerificationBytes + 1;
        var response = await _factory.CreateClient("dev-ingest-token").SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_missing_a_referenced_screenshot_is_refused_and_writes_nothing()
    {
        var zip = ZipBuilder.Zip(
            ("steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("missing-shot"))));
        var response = await PostZip(zip);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var listed = await _factory.CreateClient("dev-reader").GetAsync("/api/kb/articles/missing-shot");
        Assert.Equal(HttpStatusCode.NotFound, listed.StatusCode);
    }

    [Fact]
    public async Task A_zip_entry_path_collapses_to_its_basename()
    {
        var zip = ZipBuilder.Zip(
            ("nested/steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("path-safe-shot", runId: "run-1", screenshot: "passwd.png"))),
            ("../../etc/passwd.png", [1, 2, 3]));
        var response = await PostZip(zip);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // The stored key must be the collapsed basename under the article's
        // revision — nothing outside that prefix.
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        var revisionId = body!["revisionId"]!.GetValue<string>();
        // A reviewer, because the revision this belongs to is still in review
        // and a reader may not see media of something not yet published.
        var asset = await (await _factory.CreateSignedInClient("rae@kebab.local", "reviewer"))
            .GetAsync($"/assets/path-safe-shot/{revisionId}/passwd.png");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal(new byte[] { 1, 2, 3 }, await asset.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_bare_ingest_token_is_accepted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(CaptureBuilder.Json("bare-token-article", runId: "run-1"), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_bomb_declared_size_is_refused_before_inflate()
    {
        var bytes = RawZip.WithEntries(
            RawZip.Stored("huge.bin", declaredUncompressed: IngestLimits.MaxEntryBytes + 1));
        var response = await PostZip(bytes);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public void A_zip_that_under_declares_its_inflated_size_never_yields_the_hidden_payload()
    {
        // The headers claim ten uncompressed bytes while the deflate stream
        // actually holds far more. .NET's ZipArchive clamps every entry read
        // to the declared size (verified empirically), so the hidden payload
        // can never reach storage; ZipCapture's own during-inflation caps
        // remain as defense-in-depth should that runtime guarantee change.
        var steps = Encoding.UTF8.GetBytes(CaptureBuilder.Json("under-declared-bomb", screenshot: "lying.bin"));
        var bytes = RawZip.WithEntries(
            RawZip.Stored("steps.json", payload: steps, declaredUncompressed: steps.Length),
            RawZip.Deflated("lying.bin", Deflate(IngestLimits.MaxEntryBytes + 1024), declaredUncompressed: 10));

        var opened = ZipCapture.Open(bytes);
        Assert.Null(opened.Error);
        Assert.NotNull(opened.Capture);
        Assert.Equal(10, opened.Capture!.Assets["lying.bin"].Length);
    }

    private async Task<HttpResponseMessage> PostZip(byte[] zip, string contentType = "application/zip")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return await _factory.CreateClient("dev-ingest-token").SendAsync(request);
    }

    private async Task<(HttpStatusCode Status, JsonObject? Body)> PostCapture(
        string slug,
        string runId,
        string overview,
        byte[] png)
    {
        var response = await PostZip(ZipBuilder.CaptureZip(slug, runId, overview, png));
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonObject>());
    }

    private static byte[] Deflate(long zeroCount)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            var chunk = new byte[81920];
            var remaining = zeroCount;
            while (remaining > 0)
            {
                var take = (int)Math.Min(chunk.Length, remaining);
                deflate.Write(chunk, 0, take);
                remaining -= take;
            }
        }

        return output.ToArray();
    }

    /// <summary>Streams zeros without ever declaring a length.</summary>
    private sealed class ZeroStream(long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var take = (int)Math.Min(count, length - _position);
            if (take <= 0)
            {
                return 0;
            }

            Array.Clear(buffer, offset, take);
            _position += take;
            return take;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// Hand-written archives whose headers deliberately lie about sizes — the
    /// shapes ZipArchive itself would never produce.
    /// </summary>
    private static class RawZip
    {
        public sealed record Entry(string Name, byte[] Payload, ushort Method, long DeclaredUncompressed);

        public static Entry Stored(string name, long declaredUncompressed, byte[]? payload = null) =>
            new(name, payload ?? "x"u8.ToArray(), Method: 0, declaredUncompressed);

        public static Entry Deflated(string name, byte[] compressedPayload, long declaredUncompressed) =>
            new(name, compressedPayload, Method: 8, declaredUncompressed);

        public static byte[] WithEntries(params Entry[] entries)
        {
            using var output = new MemoryStream();
            var locals = new List<(Entry Entry, int Offset)>();
            foreach (var entry in entries)
            {
                var offset = (int)output.Length;
                WriteLocal(output, entry);
                locals.Add((entry, offset));
            }

            var centralStart = (int)output.Length;
            foreach (var (entry, offset) in locals)
            {
                WriteCentral(output, entry, offset);
            }

            WriteEnd(output, locals.Count, (int)output.Length - centralStart, centralStart);
            return output.ToArray();
        }

        private static void WriteLocal(Stream stream, Entry entry)
        {
            var name = Encoding.UTF8.GetBytes(entry.Name);
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(0x04034b50);
            writer.Write((ushort)20);
            writer.Write((ushort)0);
            writer.Write(entry.Method);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0);
            writer.Write(entry.Payload.Length);
            writer.Write((int)entry.DeclaredUncompressed);
            writer.Write((ushort)name.Length);
            writer.Write((ushort)0);
            writer.Write(name);
            writer.Write(entry.Payload);
        }

        private static void WriteCentral(Stream stream, Entry entry, int localOffset)
        {
            var name = Encoding.UTF8.GetBytes(entry.Name);
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(0x02014b50);
            writer.Write((ushort)20);
            writer.Write((ushort)20);
            writer.Write((ushort)0);
            writer.Write(entry.Method);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0);
            writer.Write(entry.Payload.Length);
            writer.Write((int)entry.DeclaredUncompressed);
            writer.Write((ushort)name.Length);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0);
            writer.Write(localOffset);
            writer.Write(name);
        }

        private static void WriteEnd(Stream stream, int entries, int centralSize, int centralOffset)
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(0x06054b50);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)entries);
            writer.Write((ushort)entries);
            writer.Write(centralSize);
            writer.Write(centralOffset);
            writer.Write((ushort)0);
        }
    }
}
