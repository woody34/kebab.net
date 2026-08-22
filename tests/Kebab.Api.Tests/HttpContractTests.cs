using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kebab.Api.Tests;

public sealed class HttpContractTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;
    private readonly HttpClient _client;

    public HttpContractTests(KebabWebFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_reports_ok_without_auth()
    {
        var response = await _client.GetAsync("/api/health");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("ok", body!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Config_json_returns_complete_light_and_dark_palettes()
    {
        var response = await _client.GetAsync("/config.json");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Knowledge Base", body!["appTitle"]!.GetValue<string>());
        Assert.Equal(25, body["theme"]!["light"]!.AsObject().Count);
        Assert.Equal(25, body["theme"]!["dark"]!.AsObject().Count);
        Assert.All(body["theme"]!["light"]!.AsObject(), token => Assert.False(string.IsNullOrWhiteSpace(token.Value!.GetValue<string>())));
        Assert.All(body["theme"]!["dark"]!.AsObject(), token => Assert.False(string.IsNullOrWhiteSpace(token.Value!.GetValue<string>())));
    }

    [Fact]
    public async Task Ingest_refuses_a_bad_token()
    {
        using var request = JsonCapture();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "nope");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Unauthorized", body!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ingest_creates_an_article_from_bare_json()
    {
        using var request = JsonCapture("reporting-from-json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.True(body!["created"]!.GetValue<bool>());
        Assert.False(body["deduped"]!.GetValue<bool>());
        Assert.Equal("reporting-from-json", body["slug"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ingest_accepts_a_zip_and_refuses_a_duplicate_basename()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            WriteEntry(archive, "nested/steps.json", Encoding.UTF8.GetBytes(ValidJson("reporting-from-zip")));
            WriteEntry(archive, "01-list.png", [1, 2, 3]);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var colliding = new MemoryStream();
        using (var archive = new ZipArchive(colliding, ZipArchiveMode.Create, true))
        {
            WriteEntry(archive, "a/passwd.png", [1]);
            WriteEntry(archive, "b/passwd.png", [2]);
        }

        using var bad = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(colliding.ToArray()),
        };
        bad.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        bad.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var refused = await _client.SendAsync(bad);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task Ingest_does_not_treat_octet_stream_as_a_zip()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(ValidJson())),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Verification_records_latest_wins_outcomes()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/verification")
        {
            Content = JsonContent.Create(new
            {
                runId = "run-1",
                results = new[] { new { slug = "reporting-an-incident", outcome = "failed" } },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(1, body!["recorded"]!.GetValue<int>());
    }

    [Fact]
    public async Task Reader_may_read_published_articles_but_not_the_review_queue()
    {
        var list = await Authed("dev-reader").GetAsync("/api/kb/articles");
        list.EnsureSuccessStatusCode();
        var queue = await Authed("dev-reader").GetAsync("/api/reviews");
        Assert.Equal(HttpStatusCode.Forbidden, queue.StatusCode);
    }

    [Fact]
    public async Task Reviewer_may_see_the_queue_but_not_publish()
    {
        var queue = await Authed("dev-reviewer").GetAsync("/api/reviews");
        queue.EnsureSuccessStatusCode();
        var publish = await Authed("dev-reviewer").PostAsJsonAsync("/api/articles/missing/publish", new { });
        Assert.True(publish.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_may_reach_admin_surfaces()
    {
        var queue = await Authed("dev-admin").GetAsync("/api/reviews");
        queue.EnsureSuccessStatusCode();
        var profile = await Authed("dev-admin").GetAsync("/api/me/profile");
        profile.EnsureSuccessStatusCode();
        var me = await Authed("dev-admin").GetAsync("/api/me");
        me.EnsureSuccessStatusCode();
        var body = await me.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Ada", body!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ingest_token_does_not_authorize_publish()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/publish")
        {
            Content = JsonContent.Create(new { articleId = "missing", revisionId = "missing" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reader_is_refused_admin_feedback_triage()
    {
        var response = await Authed("dev-reader").GetAsync("/api/admin/feedback");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Published_listing_is_an_articles_array()
    {
        var response = await Authed("dev-reader").GetAsync("/api/kb/articles");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(body!["articles"]);
    }

    private HttpClient Authed(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static HttpRequestMessage JsonCapture(string slug = "reporting-an-incident")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(ValidJson(slug), Encoding.UTF8, "application/json"),
        };
        return request;
    }

    private static string ValidJson(string slug = "reporting-an-incident") =>
        $$"""
        {
          "title": "Reporting an Incident",
          "audience": "Facility staff",
          "slug": "{{slug}}",
          "category": "incident-reporting",
          "version": "1.0",
          "lastReviewed": "2026-06-25",
          "overview": "How to file an incident report.",
          "steps": [{ "label": "Open the list", "screenshotFilename": "01-list.png" }]
        }
        """;

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(bytes);
    }
}
