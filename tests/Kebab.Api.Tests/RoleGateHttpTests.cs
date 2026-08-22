using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Kebab.Api.Tests;

public sealed class RoleGateHttpTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public RoleGateHttpTests(KebabWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData("dev-reader", "/api/kb/articles", HttpStatusCode.OK)]
    [InlineData("dev-reviewer", "/api/kb/articles", HttpStatusCode.OK)]
    [InlineData("dev-admin", "/api/kb/articles", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/reviews", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/reviews", HttpStatusCode.OK)]
    [InlineData("dev-admin", "/api/reviews", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/admin/feedback", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/admin/feedback", HttpStatusCode.Forbidden)]
    [InlineData("dev-admin", "/api/admin/feedback", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/admin/article-requests", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/admin/article-requests", HttpStatusCode.Forbidden)]
    [InlineData("dev-admin", "/api/admin/article-requests", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/me/profile", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/me/inbox", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/me/bookmarks", HttpStatusCode.OK)]
    [InlineData("dev-reader", "/api/me/subscriptions", HttpStatusCode.OK)]
    public async Task Session_role_is_enforced_on_read_surfaces(string token, string path, HttpStatusCode expected)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("dev-reader", "/api/articles/missing/approve", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/articles/missing/approve", HttpStatusCode.NotFound)]
    [InlineData("dev-reader", "/api/articles/missing/publish", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/articles/missing/publish", HttpStatusCode.Forbidden)]
    [InlineData("dev-admin", "/api/articles/missing/publish", HttpStatusCode.NotFound)]
    [InlineData("dev-reader", "/api/articles/missing/archive", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", "/api/articles/missing/archive", HttpStatusCode.Forbidden)]
    [InlineData("dev-admin", "/api/articles/missing/archive", HttpStatusCode.NotFound)]
    public async Task Session_role_is_enforced_on_workflow_writes(string token, string path, HttpStatusCode expected)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PostAsJsonAsync(path, new { revisionId = "missing" });
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("dev-reader", HttpStatusCode.Forbidden)]
    [InlineData("dev-reviewer", HttpStatusCode.Forbidden)]
    [InlineData("dev-admin", HttpStatusCode.NotFound)]
    public async Task Session_role_is_enforced_on_request_triage(string token, HttpStatusCode expected)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PostAsJsonAsync("/api/admin/article-requests/missing/resolve", new { status = "in_progress" });
        Assert.Equal(expected, response.StatusCode);
    }
}
