using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Kebab.Api.Tests;

public sealed class RecordsHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly HttpClient _client;

    public RecordsHttpTests(KebabWebFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task A_reader_can_request_an_article_and_an_admin_can_resolve_or_redact_it()
    {
        var topic = $"parity-request-{Guid.NewGuid():N}";
        As("dev-reader");
        var recorded = await _client.PostAsJsonAsync("/api/kb/requests", new
        {
            topic,
            query = "How do I file?",
            context = "After hours",
        });
        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);

        As("dev-admin");
        var listed = await _client.GetFromJsonAsync<JsonArray>("/api/admin/article-requests");
        var item = listed!.First(entry => entry!["title"]!.GetValue<string>() == topic);
        var id = item!["id"]!.GetValue<string>();

        var started = await _client.PostAsJsonAsync($"/api/admin/article-requests/{id}/resolve", new { status = "in_progress" });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedBody = await started.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("in_progress", startedBody!["status"]!.GetValue<string>());

        var fulfilled = await _client.PostAsJsonAsync($"/api/admin/article-requests/{id}/resolve", new { status = "fulfilled" });
        Assert.Equal(HttpStatusCode.OK, fulfilled.StatusCode);

        var redacted = await _client.PostAsync($"/api/admin/article-requests/{id}/redact", null);
        Assert.Equal(HttpStatusCode.OK, redacted.StatusCode);
        var redactedBody = await redacted.Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(string.IsNullOrEmpty(redactedBody!["redactedAt"]!.GetValue<string>()));
        Assert.Equal(string.Empty, redactedBody["title"]!.GetValue<string>());
        Assert.Equal(string.Empty, redactedBody["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_reader_can_upload_a_profile_photo()
    {
        As("dev-reader");
        using var content = new MultipartFormDataContent();
        var photo = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(photo, "photo", "avatar.png");

        var response = await _client.PostAsync("/api/me/profile/photo", content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("profiles/u1/photo.png", body!["photoKey"]!.GetValue<string>());
        Assert.Contains("/assets/profiles/u1/photo.png", body["photoUrl"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bookmarks_and_subscriptions_are_soft_deleted()
    {
        var slug = $"bookmarked-{Guid.NewGuid():N}";
        As("dev-reader");
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/me/bookmarks/{slug}", null)).StatusCode);
        var saved = await _client.GetFromJsonAsync<JsonArray>("/api/me/bookmarks");
        Assert.Contains(saved!, entry => entry!["slug"]!.GetValue<string>() == slug);

        Assert.Equal(HttpStatusCode.OK, (await _client.DeleteAsync($"/api/me/bookmarks/{slug}")).StatusCode);
        var remaining = await _client.GetFromJsonAsync<JsonArray>("/api/me/bookmarks");
        Assert.DoesNotContain(remaining!, entry => entry!["slug"]!.GetValue<string>() == slug);

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync("/api/me/subscriptions/incident-reporting", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.DeleteAsync("/api/me/subscriptions/incident-reporting")).StatusCode);
        var followed = await _client.GetFromJsonAsync<JsonArray>("/api/me/subscriptions");
        Assert.DoesNotContain(followed!, entry => entry!["category"]!.GetValue<string>() == "incident-reporting");
    }

    private void As(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
}
