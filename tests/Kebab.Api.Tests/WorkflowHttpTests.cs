using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Kebab.Api.Tests;

public sealed class WorkflowHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public WorkflowHttpTests(KebabWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Requesting_changes_leaves_the_revision_in_review_and_admin_publish_records_override_reasons()
    {
        var slug = $"override-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        Assert.Equal(HttpStatusCode.Created, ingested.StatusCode);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();

        var reviewer = As("dev-reviewer");
        var verdict = await reviewer.PostAsJsonAsync($"/api/reviews/{articleId}/verdicts", new { kind = "RequestChanges" });
        Assert.Equal(HttpStatusCode.OK, verdict.StatusCode);

        var detail = await reviewer.GetFromJsonAsync<JsonObject>($"/api/reviews/{articleId}");
        Assert.Equal("Changes Requested", detail!["review"]!["state"]!.GetValue<string>());
        Assert.True(detail["review"]!["merge"]!["overrideRequired"]!.GetValue<bool>());

        var admin = As("dev-admin");
        var published = await admin.PostAsJsonAsync($"/api/articles/{articleId}/publish", new { });
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var after = await admin.GetFromJsonAsync<JsonObject>($"/api/reviews/{articleId}");
        Assert.Contains(after!["audit"]!.AsArray(), entry => entry!["overrideReasons"]!.AsArray().Count > 0);
    }

    [Fact]
    public async Task A_reviewer_can_assign_reviewers_on_an_open_review()
    {
        var slug = $"assign-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();

        var reviewer = As("dev-reviewer");
        var assigned = await reviewer.PutAsJsonAsync($"/api/reviews/{articleId}/assignees", new { uids = new[] { "u2", "u3" } });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var saved = await assigned.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(["u2", "u3"], saved!["assignees"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray());
    }

    private HttpClient As(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpResponseMessage> Ingest(string slug)
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(
                $$"""
                {
                  "title": "Reporting an Incident",
                  "audience": "Facility staff",
                  "slug": "{{slug}}",
                  "category": "incident-reporting",
                  "version": "1.0",
                  "lastReviewed": "2026-06-25",
                  "overview": "How to file.",
                  "steps": [{ "label": "Open", "screenshotFilename": "01.png" }]
                }
                """,
                Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        return await client.SendAsync(request);
    }
}
