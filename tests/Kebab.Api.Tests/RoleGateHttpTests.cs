using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Kebab.Api.Tests;

public sealed class RoleGateHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public RoleGateHttpTests(KebabWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData(null, "GET", "/config.json", 200)]
    [InlineData(null, "GET", "/api/health", 200)]
    [InlineData(null, "GET", "/api/me", 401)]
    [InlineData(null, "GET", "/api/kb/articles", 401)]
    [InlineData(null, "GET", "/api/kb/articles/missing", 401)]
    [InlineData(null, "GET", "/api/reviews", 401)]
    [InlineData(null, "GET", "/api/reviews/missing", 401)]
    [InlineData(null, "GET", "/api/me/profile", 401)]
    [InlineData(null, "GET", "/api/me/inbox", 401)]
    [InlineData(null, "GET", "/api/me/bookmarks", 401)]
    [InlineData(null, "GET", "/api/me/subscriptions", 401)]
    [InlineData(null, "GET", "/api/admin/feedback", 401)]
    [InlineData(null, "GET", "/api/admin/article-requests", 401)]
    [InlineData("dev-reader", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-reviewer", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-admin", "GET", "/api/kb/articles", 200)]
    [InlineData("dev-reader", "GET", "/api/kb/articles/missing", 404)]
    [InlineData("dev-reader", "GET", "/api/reviews", 403)]
    [InlineData("dev-reviewer", "GET", "/api/reviews", 200)]
    [InlineData("dev-admin", "GET", "/api/reviews", 200)]
    [InlineData("dev-reader", "GET", "/api/reviews/missing", 403)]
    [InlineData("dev-reviewer", "GET", "/api/reviews/missing", 404)]
    [InlineData("dev-admin", "GET", "/api/reviews/missing", 404)]
    [InlineData("dev-reader", "GET", "/api/admin/feedback", 403)]
    [InlineData("dev-reviewer", "GET", "/api/admin/feedback", 403)]
    [InlineData("dev-admin", "GET", "/api/admin/feedback", 200)]
    [InlineData("dev-reader", "GET", "/api/admin/article-requests", 403)]
    [InlineData("dev-reviewer", "GET", "/api/admin/article-requests", 403)]
    [InlineData("dev-admin", "GET", "/api/admin/article-requests", 200)]
    [InlineData("dev-reader", "GET", "/api/me/profile", 200)]
    [InlineData("dev-reader", "GET", "/api/me/inbox", 200)]
    [InlineData("dev-reader", "GET", "/api/me/bookmarks", 200)]
    [InlineData("dev-reader", "GET", "/api/me/subscriptions", 200)]
    public async Task Session_role_is_enforced_on_read_surfaces(string? token, string method, string path, int expected)
    {
        var response = await Send(token, method, path, null);
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
    }

    [Theory]
    [InlineData(null, "POST", "/api/articles/missing/approve", 401)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/approve", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/approve", 404)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/approve", 404)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/reject", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/reject", 404)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/resubmit", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/resubmit", 404)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/publish", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/publish", 403)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/publish", 404)]
    [InlineData("dev-reader", "POST", "/api/articles/missing/archive", 403)]
    [InlineData("dev-reviewer", "POST", "/api/articles/missing/archive", 403)]
    [InlineData("dev-admin", "POST", "/api/articles/missing/archive", 404)]
    [InlineData("dev-reader", "POST", "/api/reviews/missing/verdicts", 403)]
    [InlineData("dev-reviewer", "POST", "/api/reviews/missing/verdicts", 404)]
    [InlineData("dev-reader", "PUT", "/api/reviews/missing/assignees", 403)]
    [InlineData("dev-reviewer", "PUT", "/api/reviews/missing/assignees", 404)]
    [InlineData(null, "PUT", "/api/reviews/missing/assignees", 401)]
    [InlineData("dev-reader", "POST", "/api/admin/article-requests/missing/resolve", 403)]
    [InlineData("dev-reviewer", "POST", "/api/admin/article-requests/missing/resolve", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/article-requests/missing/resolve", 404)]
    [InlineData("dev-reader", "POST", "/api/admin/article-requests/missing/redact", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/article-requests/missing/redact", 404)]
    [InlineData("dev-reader", "POST", "/api/admin/feedback/missing/resolve", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/feedback/missing/resolve", 404)]
    [InlineData("dev-reader", "POST", "/api/admin/feedback/missing/redact", 403)]
    [InlineData("dev-admin", "POST", "/api/admin/feedback/missing/redact", 404)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/feedback", 404)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/helpfulness", 404)]
    [InlineData("dev-reader", "POST", "/api/kb/articles/missing/print", 404)]
    [InlineData("dev-reader", "POST", "/api/kb/requests", 200)]
    [InlineData("dev-reader", "POST", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-reader", "DELETE", "/api/me/bookmarks/role-gate", 200)]
    [InlineData("dev-reader", "POST", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-reader", "DELETE", "/api/me/subscriptions/ops", 200)]
    [InlineData("dev-reader", "PUT", "/api/me/profile", 200)]
    [InlineData("dev-reader", "POST", "/api/me/inbox/missing/read", 404)]
    [InlineData(null, "POST", "/api/me/bookmarks/role-gate", 401)]
    public async Task Session_role_is_enforced_on_writes(string? token, string method, string path, int expected)
    {
        object body = path.Contains("/verdicts", StringComparison.Ordinal) ? new { kind = "Comment" }
            : path.Contains("/assignees", StringComparison.Ordinal) ? new { uids = new[] { "u2" } }
            : path.Contains("/resolve", StringComparison.Ordinal) ? new { status = "in_progress" }
            : path.Contains("/feedback", StringComparison.Ordinal) ? new { message = "note" }
            : path.Contains("/helpfulness", StringComparison.Ordinal) ? new { helpful = true }
            : path.Contains("/requests", StringComparison.Ordinal) ? new { topic = "role-gate", query = "How?", context = (string?)null }
            : path.Contains("/profile", StringComparison.Ordinal) ? new { displayName = "Rhea", title = (string?)null, credentials = (string?)null, bio = (string?)null, displayConsent = false }
            : new { revisionId = "missing" };
        var response = await Send(token, method, path, body);
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
    }

    private async Task<HttpResponseMessage> Send(string? token, string method, string path, object? body)
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (method is not "GET" and not "DELETE")
        {
            request.Content = JsonContent.Create(body ?? new { });
        }

        return await client.SendAsync(request);
    }
}
