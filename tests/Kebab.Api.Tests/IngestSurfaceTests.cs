using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Kebab.Api;

namespace Kebab.Api.Tests;

public sealed class IngestSurfaceTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public IngestSurfaceTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Ingest_accepts_multipart_and_x_zip_compressed()
    {
        var slug = "from-multipart";
        var zip = CaptureZip(slug);
        using var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(zip);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        multipart.Add(file, "file", "capture.zip");

        var posted = Authed();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest") { Content = multipart };
        var response = await posted.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var compressed = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(CaptureZip("from-x-zip")),
        };
        compressed.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-zip-compressed");
        compressed.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var second = await _factory.CreateClient().SendAsync(compressed);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task A_replayed_source_run_is_deduped_and_an_identical_recapture_is_no_change()
    {
        var client = Authed();
        var first = await PostZip(client, "idempotent-run", "run-1", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.True(first.Body!["created"]!.GetValue<bool>());

        var replay = await PostZip(client, "idempotent-run", "run-1", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.OK, replay.Status);
        Assert.True(replay.Body!["deduped"]!.GetValue<bool>());
        Assert.Equal(first.Body["revisionId"]!.GetValue<string>(), replay.Body["revisionId"]!.GetValue<string>());

        var unchanged = await PostZip(client, "idempotent-run", "run-2", "How to file.", [1, 2, 3]);
        Assert.Equal(HttpStatusCode.OK, unchanged.Status);
        Assert.True(unchanged.Body!["noChange"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_material_change_supersedes_the_open_head()
    {
        var client = Authed();
        var first = await PostZip(client, "supersede-http", "run-1", "First overview.", [1]);
        var second = await PostZip(client, "supersede-http", "run-2", "Changed overview.", [1]);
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
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_with_too_many_entries_is_refused_before_it_is_kept()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            Write(archive, "steps.json", Encoding.UTF8.GetBytes(Steps("too-many-entries")));
            for (var index = 0; index < IngestLimits.MaxEntries; index++)
            {
                Write(archive, $"pad-{index}.bin", [1]);
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_declared_zip_total_over_the_cap_is_refused_before_inflate()
    {
        var bytes = ZipWithDeclaredSizes(
            ("a.bin", IngestLimits.MaxEntryBytes),
            ("b.bin", IngestLimits.MaxEntryBytes),
            ("c.bin", IngestLimits.MaxEntryBytes),
            ("d.bin", IngestLimits.MaxEntryBytes),
            ("e.bin", 1));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(bytes),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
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
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_missing_a_referenced_screenshot_is_refused_and_writes_nothing()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            Write(archive, "steps.json", Encoding.UTF8.GetBytes(Steps("missing-shot")));
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var listed = await Authed("dev-reader").GetAsync("/api/kb/articles/missing-shot");
        Assert.Equal(HttpStatusCode.NotFound, listed.StatusCode);
    }

    [Fact]
    public async Task A_zip_entry_path_collapses_to_its_basename()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            Write(archive, "nested/steps.json", Encoding.UTF8.GetBytes(Steps("path-safe-shot", screenshot: "passwd.png")));
            Write(archive, "../../etc/passwd.png", [1, 2, 3]);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_bare_ingest_token_is_accepted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(Steps("bare-token-article"), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_zip_bomb_declared_size_is_refused_before_inflate()
    {
        var bytes = ZipWithDeclaredSize("huge.bin", IngestLimits.MaxEntryBytes + 1);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(bytes),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _factory.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    private HttpClient Authed()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        return client;
    }

    private static async Task<(HttpStatusCode Status, JsonObject? Body)> PostZip(
        HttpClient client,
        string slug,
        string runId,
        string overview,
        byte[] png)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(CaptureZip(slug, runId, overview, png)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonObject>());
    }

    private static byte[] CaptureZip(
        string slug,
        string runId = "run-1",
        string overview = "How to file.",
        byte[]? png = null)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            Write(archive, "nested/steps.json", Encoding.UTF8.GetBytes(Steps(slug, runId, overview)));
            Write(archive, "01-list.png", png ?? [1, 2, 3]);
        }

        return zip.ToArray();
    }

    private HttpClient Authed(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string Steps(string slug, string runId = "run-1", string overview = "How to file.", string screenshot = "01-list.png") =>
        $$"""
        {
          "title": "Reporting an Incident",
          "audience": "Facility staff",
          "slug": "{{slug}}",
          "category": "incident-reporting",
          "version": "1.0",
          "lastReviewed": "2026-06-25",
          "overview": "{{overview}}",
          "sourceRunId": "{{runId}}",
          "steps": [{ "label": "Open the list", "screenshotFilename": "{{screenshot}}" }]
        }
        """;

    private static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    /// <summary>
    /// A stored zip entry whose header claims a huge uncompressed size while
    /// carrying almost no payload — the zip-bomb guard must refuse it before
    /// inflating.
    /// </summary>
    private static byte[] ZipWithDeclaredSize(string name, long uncompressed) =>
        ZipWithDeclaredSizes((name, uncompressed));

    private static byte[] ZipWithDeclaredSizes(params (string Name, long Uncompressed)[] entries)
    {
        using var output = new MemoryStream();
        var payload = "x"u8.ToArray();
        var locals = new List<(byte[] Name, long Uncompressed, int Offset)>();
        foreach (var entry in entries)
        {
            var nameBytes = Encoding.UTF8.GetBytes(entry.Name);
            var offset = (int)output.Length;
            WriteLocal(output, nameBytes, payload, entry.Uncompressed);
            locals.Add((nameBytes, entry.Uncompressed, offset));
        }

        var centralStart = (int)output.Length;
        foreach (var entry in locals)
        {
            WriteCentral(output, entry.Name, payload, entry.Uncompressed, entry.Offset);
        }

        WriteEnd(output, locals.Count, (int)output.Length - centralStart, centralStart);
        return output.ToArray();
    }

    private static void WriteLocal(Stream stream, byte[] name, byte[] payload, long uncompressed)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(0x04034b50);
        writer.Write((ushort)20);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write(0);
        writer.Write(payload.Length);
        writer.Write((int)uncompressed);
        writer.Write((ushort)name.Length);
        writer.Write((ushort)0);
        writer.Write(name);
        writer.Write(payload);
    }

    private static void WriteCentral(Stream stream, byte[] name, byte[] payload, long uncompressed, int localOffset)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write(0x02014b50);
        writer.Write((ushort)20);
        writer.Write((ushort)20);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write(0);
        writer.Write(payload.Length);
        writer.Write((int)uncompressed);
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
