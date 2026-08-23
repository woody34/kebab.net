using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Kebab.TestSupport;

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

        var reviewer = _factory.CreateClient("dev-reviewer");
        var verdict = await reviewer.PostAsJsonAsync($"/api/reviews/{articleId}/verdicts", new { kind = "RequestChanges" });
        Assert.Equal(HttpStatusCode.OK, verdict.StatusCode);

        var detail = await reviewer.GetFromJsonAsync<JsonObject>($"/api/reviews/{articleId}");
        Assert.Equal("Changes Requested", detail!["review"]!["state"]!.GetValue<string>());
        Assert.True(detail["review"]!["merge"]!["overrideRequired"]!.GetValue<bool>());

        var admin = _factory.CreateClient("dev-admin");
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

        var reviewer = _factory.CreateClient("dev-reviewer");
        var assigned = await reviewer.PutAsJsonAsync($"/api/reviews/{articleId}/assignees", new { uids = new[] { "u2", "u3" } });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var saved = await assigned.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(["u2", "u3"], saved!["assignees"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray());
    }

    [Fact]
    public async Task An_unknown_verdict_kind_is_refused()
    {
        var slug = $"verdict-kind-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();

        var reviewer = _factory.CreateClient("dev-reviewer");
        var refused = await reviewer.PostAsJsonAsync($"/api/reviews/{articleId}/verdicts", new { kind = "Destroy" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var error = await refused.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Unknown verdict kind \"Destroy\"", error!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_machine_publish_token_drives_an_approved_revision_live()
    {
        var slug = $"machine-publish-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        Assert.Equal(HttpStatusCode.Created, ingested.StatusCode);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();
        var revisionId = body["revisionId"]!.GetValue<string>();

        var approved = await _factory.CreateClient("dev-reviewer")
            .PostAsJsonAsync($"/api/articles/{articleId}/approve", new { revisionId });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        using var publish = new HttpRequestMessage(HttpMethod.Post, "/api/publish")
        {
            Content = JsonContent.Create(new { articleId, revisionId }),
        };
        publish.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-publish-token");
        var published = await _factory.CreateClient().SendAsync(publish);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var confirmation = await published.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(revisionId, confirmation!["revisionId"]!.GetValue<string>());

        var live = await _factory.CreateClient("dev-reader").GetFromJsonAsync<JsonObject>($"/api/kb/articles/{slug}");
        Assert.Equal(revisionId, live!["revisionId"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_missing_article_and_a_missing_review_are_named_distinctly()
    {
        var reviewer = _factory.CreateClient("dev-reviewer");
        var noArticle = await reviewer.PostAsJsonAsync("/api/articles/missing/reject", new { });
        Assert.Equal(HttpStatusCode.NotFound, noArticle.StatusCode);
        var noArticleBody = await noArticle.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Article not found", noArticleBody!["error"]!.GetValue<string>());

        // Publish the article so its review closes: the article then exists,
        // but no OPEN review does — the 404 must blame the review.
        var slug = $"closed-review-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();
        var revisionId = body["revisionId"]!.GetValue<string>();
        Assert.Equal(
            HttpStatusCode.OK,
            (await reviewer.PostAsJsonAsync($"/api/articles/{articleId}/approve", new { revisionId })).StatusCode);
        var admin = _factory.CreateClient("dev-admin");
        Assert.Equal(
            HttpStatusCode.OK,
            (await admin.PostAsJsonAsync($"/api/articles/{articleId}/publish", new { })).StatusCode);

        var noReview = await reviewer.PostAsJsonAsync($"/api/articles/{articleId}/reject", new { });
        Assert.Equal(HttpStatusCode.NotFound, noReview.StatusCode);
        var noReviewBody = await noReview.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Review not found", noReviewBody!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_ingest_token_is_refused_on_the_publish_route_even_for_a_real_article()
    {
        var slug = $"publish-token-gate-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();

        using var publish = new HttpRequestMessage(HttpMethod.Post, "/api/publish")
        {
            Content = JsonContent.Create(new
            {
                articleId = body!["articleId"]!.GetValue<string>(),
                revisionId = body["revisionId"]!.GetValue<string>(),
            }),
        };
        publish.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        var refused = await _factory.CreateClient().SendAsync(publish);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Fact]
    public async Task The_review_queue_shows_a_note_count_only_when_a_reviewer_left_a_comment()
    {
        var slug = $"queue-notes-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug);
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();

        var reviewer = _factory.CreateClient("dev-reviewer");
        var before = await reviewer.GetFromJsonAsync<JsonObject>("/api/reviews");
        var silent = Row(before!["inReview"]!.AsArray(), articleId);
        Assert.Equal(0, silent!["noteCount"]!.GetValue<int>());

        Assert.Equal(
            HttpStatusCode.OK,
            (await reviewer.PostAsJsonAsync($"/api/reviews/{articleId}/verdicts", new
            {
                kind = "Comment",
                comment = "Walkthrough length looks off.",
            })).StatusCode);

        var after = await reviewer.GetFromJsonAsync<JsonObject>("/api/reviews");
        var noted = Row(after!["inReview"]!.AsArray(), articleId);
        Assert.Equal(1, noted!["noteCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task Needs_reverification_names_a_failing_check_and_review_detail_carries_the_proposal()
    {
        var slug = $"queue-stale-{Guid.NewGuid():N}";
        var ingested = await Ingest(slug, "capture-32273884648");
        var body = await ingested.Content.ReadFromJsonAsync<JsonObject>();
        var articleId = body!["articleId"]!.GetValue<string>();
        var revisionId = body["revisionId"]!.GetValue<string>();

        var reviewer = _factory.CreateClient("dev-reviewer");
        var detail = await reviewer.GetFromJsonAsync<JsonObject>($"/api/reviews/{articleId}");
        Assert.Equal("capture-32273884648", detail!["proposedSourceRunId"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(detail["proposedBody"]!.GetValue<string>()));

        Assert.Equal(
            HttpStatusCode.OK,
            (await reviewer.PostAsJsonAsync($"/api/articles/{articleId}/approve", new { revisionId })).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _factory.CreateClient("dev-admin").PostAsJsonAsync($"/api/articles/{articleId}/publish", new { })).StatusCode);

        using var verification = new HttpRequestMessage(HttpMethod.Post, "/api/verification")
        {
            Content = JsonContent.Create(new
            {
                runId = "stale-run",
                results = new[] { new { slug, outcome = "failed" } },
            }),
        };
        verification.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().SendAsync(verification)).StatusCode);

        var queue = await reviewer.GetFromJsonAsync<JsonObject>("/api/reviews");
        var stale = Row(queue!["needsReverification"]!.AsArray(), articleId);
        Assert.Equal("Check failing", stale!["staleReason"]!.GetValue<string>());
        Assert.Equal("1.0", stale["version"]!.GetValue<string>());
    }

    private static JsonNode? Row(JsonArray rows, string articleId) =>
        rows.FirstOrDefault(row => row!["articleId"]!.GetValue<string>() == articleId);

    private async Task<HttpResponseMessage> Ingest(string slug, string? runId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new StringContent(CaptureBuilder.Json(slug, runId), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");
        return await _factory.CreateClient().SendAsync(request);
    }
}
