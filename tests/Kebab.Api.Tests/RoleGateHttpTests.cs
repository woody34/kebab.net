using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Kebab.Api.Tests;

/// <summary>
/// The complete role matrix: every human route probed as anonymous, reader,
/// reviewer, and admin. 404 rows use missing ids, so a row proves only the
/// gate, never the workload.
/// </summary>
public sealed class RoleGateHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public RoleGateHttpTests(KebabWebFactory factory) => _factory = factory;

    [Theory]
    // Open surfaces.
    [InlineData(null, "GET", "/api/auth/plugin", 200)]
    [InlineData(null, "GET", "/api/auth/demo", 200)]
    [InlineData("dev-reader", "GET", "/api/auth/demo", 200)]
    [InlineData("dev-admin", "GET", "/api/auth/demo", 200)]
    [InlineData("dev-reader", "GET", "/config.json", 200)]
    [InlineData(null, "GET", "/api/health", 200)]
    [InlineData("dev-admin", "GET", "/api/health", 200)]
    // Session surface. Anonymous is an answer here, not a refusal: the login
    // page asks who you are before it decides whether to redirect you.
    [InlineData(null, "GET", "/api/me", 200)]
    [InlineData("dev-reader", "GET", "/api/me", 200)]
    [InlineData("dev-reviewer", "GET", "/api/me", 200)]
    [InlineData("dev-admin", "GET", "/api/me", 200)]
    // Published articles.
    [InlineData(null, "GET", "/api/kb/articles", 401)]
    [InlineData("dev-reader", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-reviewer", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-admin", "GET", "/api/kb/articles", 200)]
    [InlineData(null, "GET", "/api/kb/articles/missing", 401)]
    [InlineData("dev-reader", "GET", "/api/kb/articles/missing", 404)]
    [InlineData("dev-reviewer", "GET", "/api/kb/articles/missing", 404)]
    [InlineData("dev-admin", "GET", "/api/kb/articles/missing", 404)]
    // Review queue and detail.
    [InlineData(null, "GET", "/api/reviews", 401)]
    [InlineData("dev-reader", "GET", "/api/reviews", 403)]
    [InlineData("dev-reviewer", "GET", "/api/reviews", 200)]
    [InlineData("dev-admin", "GET", "/api/reviews", 200)]
    [InlineData(null, "GET", "/api/reviews/missing", 401)]
    [InlineData("dev-reader", "GET", "/api/reviews/missing", 403)]
    [InlineData("dev-reviewer", "GET", "/api/reviews/missing", 404)]
    [InlineData("dev-admin", "GET", "/api/reviews/missing", 404)]
    // Personal read surfaces.
    [InlineData(null, "GET", "/api/me/profile", 401)]
    [InlineData("dev-reader", "GET", "/api/me/profile", 200)]
    [InlineData("dev-reviewer", "GET", "/api/me/profile", 200)]
    [InlineData("dev-admin", "GET", "/api/me/profile", 200)]
    [InlineData(null, "GET", "/api/me/inbox", 401)]
    [InlineData("dev-reader", "GET", "/api/me/inbox", 200)]
    [InlineData("dev-reviewer", "GET", "/api/me/inbox", 200)]
    [InlineData("dev-admin", "GET", "/api/me/inbox", 200)]
    [InlineData(null, "GET", "/api/me/bookmarks", 401)]
    [InlineData("dev-reader", "GET", "/api/me/bookmarks", 200)]
    [InlineData("dev-reviewer", "GET", "/api/me/bookmarks", 200)]
    [InlineData("dev-admin", "GET", "/api/me/bookmarks", 200)]
    [InlineData(null, "GET", "/api/me/subscriptions", 401)]
    [InlineData("dev-reader", "GET", "/api/me/subscriptions", 200)]
    [InlineData("dev-reviewer", "GET", "/api/me/subscriptions", 200)]
    [InlineData("dev-admin", "GET", "/api/me/subscriptions", 200)]
    // Admin triage reads.
    [InlineData(null, "GET", "/api/admin/feedback", 401)]
    [InlineData("dev-reader", "GET", "/api/admin/feedback", 403)]
    [InlineData("dev-reviewer", "GET", "/api/admin/feedback", 403)]
    [InlineData("dev-admin", "GET", "/api/admin/feedback", 200)]
    [InlineData(null, "GET", "/api/admin/article-requests", 401)]
    [InlineData("dev-reader", "GET", "/api/admin/article-requests", 403)]
    [InlineData("dev-reviewer", "GET", "/api/admin/article-requests", 403)]
    [InlineData("dev-admin", "GET", "/api/admin/article-requests", 200)]
    [InlineData(null, "GET", "/api/control/appearance", 401)]
    [InlineData("dev-reader", "GET", "/api/control/appearance", 403)]
    [InlineData("dev-reviewer", "GET", "/api/control/appearance", 403)]
    [InlineData("dev-admin", "GET", "/api/control/appearance", 403)]
    [InlineData("dev-root", "GET", "/api/control/appearance", 200)]
    [InlineData("dev-root", "GET", "/api/me", 200)]
    [InlineData("dev-root", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-root", "GET", "/api/admin/feedback", 200)]
    [InlineData("dev-root", "GET", "/api/reviews", 403)]
    public async Task Session_role_is_enforced_on_read_surfaces(string? token, string method, string path, int expected)
    {
        var response = await Send(token, method, path);
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
    }

    [Theory]
    // Reviewer transitions.
    [InlineData(null, "POST", "/api/auth/logout", 200)]
    [InlineData("dev-reader", "POST", "/api/auth/logout", 200)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/approve", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/approve", 404)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/approve", 404)]
    [InlineData(null, "POST", "/api/articles/missing/reject", 401)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/reject", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/reject", 404)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/reject", 404)]
    [InlineData(null, "POST", "/api/articles/missing/resubmit", 401)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/resubmit", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/resubmit", 404)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/resubmit", 404)]
    // Admin transitions.
    [InlineData(null, "POST", "/api/articles/missing/publish", 401)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/publish", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/publish", 403)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/publish", 404)]
    [InlineData(null, "POST", "/api/articles/missing/archive", 401)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/archive", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/archive", 403)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/archive", 404)]
    // Review collaboration.
    [InlineData(null, "POST", "/api/reviews/missing/verdicts", 401)]
    [InlineData("dev-reader", "POST", "/api/reviews/missing/verdicts", 403)]
    [InlineData("dev-reviewer", "POST", "/api/reviews/missing/verdicts", 404)]
    [InlineData("dev-admin", "POST", "/api/reviews/missing/verdicts", 404)]
    [InlineData(null, "PUT", "/api/reviews/missing/assignees", 401)]
    [InlineData("dev-reader", "PUT", "/api/reviews/missing/assignees", 403)]
    [InlineData("dev-reviewer", "PUT", "/api/reviews/missing/assignees", 404)]
    [InlineData("dev-admin", "PUT", "/api/reviews/missing/assignees", 404)]
    // Bookmarks.
    [InlineData(null, "POST", "/api/me/bookmarks/role-gate", 401)]
    [InlineData("dev-reader", "POST", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-reviewer", "POST", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-admin", "POST", "/api/me/bookmarks/role-gate", 200)]
    [InlineData(null, "DELETE", "/api/me/bookmarks/role-gate", 401)]
    [InlineData("dev-reader", "DELETE", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-reviewer", "DELETE", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-admin", "DELETE", "/api/me/bookmarks/role-gate", 200)]
    // Subscriptions.
    [InlineData(null, "POST", "/api/me/subscriptions/ops", 401)]
    [InlineData("dev-reader", "POST", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-reviewer", "POST", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-admin", "POST", "/api/me/subscriptions/ops", 200)]
    [InlineData(null, "DELETE", "/api/me/subscriptions/ops", 401)]
    [InlineData("dev-reader", "DELETE", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-reviewer", "DELETE", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-admin", "DELETE", "/api/me/subscriptions/ops", 200)]
    // Profile and photo.
    [InlineData(null, "PATCH", "/api/me/profile", 401)]
    [InlineData("dev-reader", "PATCH", "/api/me/profile", 200)]
    [InlineData("dev-reviewer", "PATCH", "/api/me/profile", 200)]
    [InlineData("dev-admin", "PATCH", "/api/me/profile", 200)]
    [InlineData(null, "PHOTO", "/api/me/profile/photo", 401)]
    [InlineData("dev-reader", "PHOTO", "/api/me/profile/photo", 200)]
    [InlineData("dev-reviewer", "PHOTO", "/api/me/profile/photo", 200)]
    [InlineData("dev-admin", "PHOTO", "/api/me/profile/photo", 200)]
    // Inbox.
    [InlineData(null, "POST", "/api/me/inbox/missing/read", 401)]
    [InlineData("dev-reader", "POST", "/api/me/inbox/missing/read", 404)]
    [InlineData("dev-reviewer", "POST", "/api/me/inbox/missing/read", 404)]
    [InlineData("dev-admin", "POST", "/api/me/inbox/missing/read", 404)]
    [InlineData(null, "POST", "/api/me/inbox/read-all", 401)]
    [InlineData("dev-reader", "POST", "/api/me/inbox/read-all", 200)]
    [InlineData("dev-reviewer", "POST", "/api/me/inbox/read-all", 200)]
    [InlineData("dev-admin", "POST", "/api/me/inbox/read-all", 200)]
    // Article reactions.
    [InlineData(null, "POST", "/api/kb/articles/missing/feedback", 401)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/feedback", 404)]
    [InlineData("dev-reviewer", "POST", "/api/kb/articles/missing/feedback", 404)]
    [InlineData("dev-admin", "POST", "/api/kb/articles/missing/feedback", 404)]
    [InlineData(null, "POST", "/api/kb/articles/missing/helpfulness", 401)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/helpfulness", 404)]
    [InlineData("dev-reviewer", "POST", "/api/kb/articles/missing/helpfulness", 404)]
    [InlineData("dev-admin", "POST", "/api/kb/articles/missing/helpfulness", 404)]
    [InlineData(null, "POST", "/api/kb/articles/missing/print", 401)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/print", 404)]
    [InlineData("dev-reviewer", "POST", "/api/kb/articles/missing/print", 404)]
    [InlineData("dev-admin", "POST", "/api/kb/articles/missing/print", 404)]
    // Article requests.
    [InlineData(null, "POST", "/api/kb/requests", 401)]
    [InlineData("dev-reader", "POST", "/api/kb/requests", 200)]
    [InlineData("dev-reviewer", "POST", "/api/kb/requests", 200)]
    [InlineData("dev-admin", "POST", "/api/kb/requests", 200)]
    // Admin triage writes.
    [InlineData(null, "POST", "/api/admin/article-requests/missing/resolve", 401)]
    [InlineData("dev-reader", "POST", "/api/admin/article-requests/missing/resolve", 403)]
    [InlineData("dev-reviewer", "POST", "/api/admin/article-requests/missing/resolve", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/article-requests/missing/resolve", 404)]
    [InlineData(null, "POST", "/api/admin/article-requests/missing/redact", 401)]
    [InlineData("dev-reader", "POST", "/api/admin/article-requests/missing/redact", 403)]
    [InlineData("dev-reviewer", "POST", "/api/admin/article-requests/missing/redact", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/article-requests/missing/redact", 404)]
    [InlineData(null, "POST", "/api/admin/feedback/missing/resolve", 401)]
    [InlineData("dev-reader", "POST", "/api/admin/feedback/missing/resolve", 403)]
    [InlineData("dev-reviewer", "POST", "/api/admin/feedback/missing/resolve", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/feedback/missing/resolve", 404)]
    [InlineData(null, "POST", "/api/admin/feedback/missing/redact", 401)]
    [InlineData("dev-reader", "POST", "/api/admin/feedback/missing/redact", 403)]
    [InlineData("dev-reviewer", "POST", "/api/admin/feedback/missing/redact", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/feedback/missing/redact", 404)]
    [InlineData(null, "PATCH", "/api/control/appearance", 401)]
    [InlineData("dev-reader", "PATCH", "/api/control/appearance", 403)]
    [InlineData("dev-admin", "PATCH", "/api/control/appearance", 403)]
    [InlineData("dev-root", "PATCH", "/api/control/appearance", 200)]
    public async Task Session_role_is_enforced_on_writes(string? token, string method, string path, int expected)
    {
        var response = await Send(token, method, path);
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
    }

    private async Task<HttpResponseMessage> Send(string? token, string method, string path)
    {
        var client = _factory.CreateClient();
        using var request = method == "PHOTO"
            ? PhotoRequest(path)
            : new HttpRequestMessage(new HttpMethod(method), path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (method is not "GET" and not "DELETE" and not "PHOTO")
        {
            request.Content = JsonContent.Create(BodyFor(path));
            if (method == "PATCH")
            {
                // A patch route reads merge patch and refuses plain JSON, so a
                // role check has to knock on the door the right way to reach
                // the gate it is testing.
                request.Content.Headers.ContentType =
                    new MediaTypeHeaderValue("application/merge-patch+json");
            }
        }

        return await client.SendAsync(request);
    }

    private static object BodyFor(string path) =>
        path.Contains("/verdicts", StringComparison.Ordinal) ? new { kind = "Comment" }
        : path.Contains("/assignees", StringComparison.Ordinal) ? new { uids = new[] { "u2" } }
        : path.Contains("/resolve", StringComparison.Ordinal) ? new { status = "in_progress" }
        : path.Contains("/feedback", StringComparison.Ordinal) ? new { message = "note" }
        : path.Contains("/helpfulness", StringComparison.Ordinal) ? new { helpful = true }
        : path.Contains("/requests", StringComparison.Ordinal) ? new { topic = "role-gate", query = "How?", context = (string?)null }
        : path.Contains("/profile", StringComparison.Ordinal) ? new { displayName = "Rhea" }
        : new { revisionId = "missing" };

    private static HttpRequestMessage PhotoRequest(string path)
    {
        var content = new MultipartFormDataContent();
        var photo = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(photo, "photo", "gate.png");
        return new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
    }
}
