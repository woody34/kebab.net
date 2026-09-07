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
    public async Task A_photo_whose_bytes_do_not_match_its_extension_is_refused()
    {
        As("dev-reader");
        using var content = new MultipartFormDataContent();
        var photo = new ByteArrayContent("<html>nope</html>"u8.ToArray());
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(photo, "photo", "avatar.png");

        var response = await _client.PostAsync("/api/me/profile/photo", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Photo contents do not match the file type", body!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_over_long_text_field_is_refused_with_a_first_offender_message()
    {
        As("dev-reader");
        var response = await _client.PostAsJsonAsync("/api/kb/articles/any-slug/feedback", new
        {
            message = new string('x', 10_001),
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Field \"message\" must be at most 10000 characters", body!["error"]!.GetValue<string>());

        var profile = await _client.PatchAsMergeAsync("/api/me/profile", new
        {
            displayName = new string('y', 501),
        });
        Assert.Equal(HttpStatusCode.BadRequest, profile.StatusCode);
        var profileBody = await profile.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Field \"displayName\" must be at most 500 characters", profileBody!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_profile_patch_moves_only_the_fields_it_carries()
    {
        As("dev-reviewer");
        Assert.Equal(HttpStatusCode.OK, (await _client.PatchAsMergeAsync("/api/me/profile", new
        {
            displayName = "Rae Patch",
            title = "Clinical Lead",
            bio = "Reviews credentialing guides.",
            displayConsent = true,
        })).StatusCode);

        // The regression a whole-record write kept causing: a form that owns
        // one field carried its own idea of the rest and reverted them.
        var patched = await _client.PatchAsMergeAsync("/api/me/profile", new { title = "Director" });
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var body = await patched.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Director", body!["title"]!.GetValue<string>());
        Assert.Equal("Rae Patch", body["displayName"]!.GetValue<string>());
        Assert.Equal("Reviews credentialing guides.", body["bio"]!.GetValue<string>());
        Assert.True(body["displayConsent"]!.GetValue<bool>());

        // An explicit null is the one way to clear an optional field.
        var cleared = await _client.PatchAsMergeAsync("/api/me/profile", new { bio = (string?)null });
        var clearedBody = await cleared.Content.ReadFromJsonAsync<JsonObject>();
        // A JSON null arrives as an absent node, which is the cleared field.
        Assert.Null(clearedBody!["bio"]);
        Assert.Equal("Director", clearedBody["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_profile_patch_refuses_a_cleared_display_name_and_a_plain_json_body()
    {
        As("dev-reader");
        var cleared = await _client.PatchAsMergeAsync("/api/me/profile", new { displayName = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, cleared.StatusCode);
        var body = await cleared.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Field \"displayName\" cannot be cleared", body!["error"]!.GetValue<string>());

        // Plain JSON is refused rather than guessed at: the two formats
        // disagree about what a null in the body means.
        var wrongType = await _client.PatchAsJsonAsync("/api/me/profile", new { title = "Nope" });
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
    }

    [Fact]
    public async Task An_over_limit_photo_is_refused_as_too_large()
    {
        As("dev-reader");
        using var content = new MultipartFormDataContent();
        var photo = new ByteArrayContent(new byte[3 * 1024 * 1024]);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(photo, "photo", "huge.png");

        var response = await _client.PostAsync("/api/me/profile/photo", content);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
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
