using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Kebab.Domain;
using Kebab.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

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
        Assert.Equal(Themes.PaletteSize, body["theme"]!["light"]!.AsObject().Count);
        Assert.Equal(Themes.PaletteSize, body["theme"]!["dark"]!.AsObject().Count);
        Assert.All(body["theme"]!["light"]!.AsObject(), token => Assert.False(string.IsNullOrWhiteSpace(token.Value!.GetValue<string>())));
        Assert.All(body["theme"]!["dark"]!.AsObject(), token => Assert.False(string.IsNullOrWhiteSpace(token.Value!.GetValue<string>())));
    }

    [Fact]
    public async Task Ingest_refuses_a_bad_token()
    {
        using var request = JsonCapture("bad-token-slug");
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
        var accepted = await PostZip(ZipBuilder.CaptureZip("reporting-from-zip"));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);

        // The colliding archive is otherwise valid — steps.json included — so
        // the refusal can only come from the duplicate basename rule.
        var colliding = ZipBuilder.Zip(
            ("steps.json", Encoding.UTF8.GetBytes(CaptureBuilder.Json("reporting-from-zip-collide", screenshot: "passwd.png"))),
            ("a/passwd.png", [1]),
            ("b/passwd.png", [2]));
        var refused = await PostZip(colliding);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Zip contains duplicate basename \"passwd.png\"", body!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Ingest_does_not_treat_octet_stream_as_a_zip()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(CaptureBuilder.Json("octet-stream-slug"))),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Verification_records_latest_wins_outcomes_in_the_read_model()
    {
        var slug = $"latest-wins-{Guid.NewGuid():N}";
        var articleBody = await PublishedArticle(slug);
        var articleId = articleBody["articleId"]!.GetValue<string>();
        Assert.NotNull(articleId);

        Assert.Equal(1, await ReportVerification(slug, "failed", "run-1"));
        var afterFailure = await _factory.CreateClient("dev-reader").GetFromJsonAsync<JsonObject>($"/api/kb/articles/{slug}");
        Assert.Equal("failed", afterFailure!["verification"]!["outcome"]!.GetValue<string>());
        Assert.True(afterFailure["stale"]!.GetValue<bool>());

        Assert.Equal(1, await ReportVerification(slug, "passed", "run-2"));
        var afterPass = await _factory.CreateClient("dev-reader").GetFromJsonAsync<JsonObject>($"/api/kb/articles/{slug}");
        Assert.Equal("passed", afterPass!["verification"]!["outcome"]!.GetValue<string>());
        Assert.Equal("run-2", afterPass["verification"]!["runId"]!.GetValue<string>());
        Assert.False(afterPass["stale"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Reader_may_read_published_articles_but_not_the_review_queue()
    {
        var list = await _factory.CreateClient("dev-reader").GetAsync("/api/kb/articles");
        list.EnsureSuccessStatusCode();
        var queue = await _factory.CreateClient("dev-reader").GetAsync("/api/reviews");
        Assert.Equal(HttpStatusCode.Forbidden, queue.StatusCode);
    }

    [Fact]
    public async Task Reviewer_may_see_the_queue_but_not_publish()
    {
        var queue = await _factory.CreateClient("dev-reviewer").GetAsync("/api/reviews");
        queue.EnsureSuccessStatusCode();
        var publish = await _factory.CreateClient("dev-reviewer").PostAsJsonAsync("/api/articles/missing/publish", new { });
        Assert.True(publish.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_may_reach_admin_surfaces()
    {
        var queue = await _factory.CreateClient("dev-admin").GetAsync("/api/reviews");
        queue.EnsureSuccessStatusCode();
        var profile = await _factory.CreateClient("dev-admin").GetAsync("/api/me/profile");
        profile.EnsureSuccessStatusCode();
        var me = await _factory.CreateClient("dev-admin").GetAsync("/api/me");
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
        var response = await _factory.CreateClient("dev-reader").GetAsync("/api/admin/feedback");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Published_listing_is_an_articles_array()
    {
        var response = await _factory.CreateClient("dev-reader").GetAsync("/api/kb/articles");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(body!["articles"]);
    }

    [Fact]
    public async Task Published_knowledge_base_responses_are_not_cached()
    {
        var client = _factory.CreateClient("dev-reader");
        var list = await client.GetAsync("/api/kb/articles");
        list.EnsureSuccessStatusCode();
        Assert.Contains("no-store", list.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Ingest, approve as reviewer, machine-publish; returns the ingest body.</summary>
    private async Task<JsonObject> PublishedArticle(string slug)
    {
        using var request = JsonCapture(slug);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var ingested = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, ingested.StatusCode);
        var body = (await ingested.Content.ReadFromJsonAsync<JsonObject>())!;
        var articleId = body["articleId"]!.GetValue<string>();
        var revisionId = body["revisionId"]!.GetValue<string>();

        var approved = await _factory.CreateClient("dev-reviewer")
            .PostAsJsonAsync($"/api/articles/{articleId}/approve", new { revisionId });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        using var publish = new HttpRequestMessage(HttpMethod.Post, "/api/publish")
        {
            Content = JsonContent.Create(new { articleId, revisionId }),
        };
        publish.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-publish-token");
        var published = await _client.SendAsync(publish);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        return body;
    }

    private async Task<int> ReportVerification(string slug, string outcome, string runId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/verification")
        {
            Content = JsonContent.Create(new { runId, results = new[] { new { slug, outcome } } }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        return body!["recorded"]!.GetValue<int>();
    }

    private async Task<HttpResponseMessage> PostZip(byte[] zip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(zip),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        return await _client.SendAsync(request);
    }

    private static HttpRequestMessage JsonCapture(string slug) =>
        new(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(CaptureBuilder.Json(slug), Encoding.UTF8, "application/json"),
        };
}

public sealed class ConfigWhenAppearanceIsDownFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings());
        builder.ConfigureServices(services =>
            services.AddSingleton<IAppearanceRepository>(new DownAppearanceStore()));
    }

    private sealed class DownAppearanceStore : IAppearanceRepository
    {
        public Task<Result<SiteAppearance, PortError>> Load() =>
            Task.FromResult(Result<SiteAppearance, PortError>.Err(
                new PortError.Backend("No sidecar is subscribed to \"kebab.data.appearance.load\".")));

        public Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance) => Load();
    }
}

public sealed class ConfigFallbackHttpTests : IClassFixture<ConfigWhenAppearanceIsDownFactory>
{
    private readonly HttpClient _client;

    public ConfigFallbackHttpTests(ConfigWhenAppearanceIsDownFactory factory) =>
        _client = factory.CreateClient();

    [Fact]
    public async Task Branding_still_loads_from_tenant_defaults_when_the_appearance_store_is_down()
    {
        var response = await _client.GetAsync("/config.json");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Knowledge Base", body!["appTitle"]!.GetValue<string>());
    }
}
