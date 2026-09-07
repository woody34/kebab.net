using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Kebab.Api.Tests;

/// <summary>
/// What a route accepts, and what a refusal looks like when it does not. Every
/// failure in this API is <c>{"error"}</c>; the framework's own refusals used to
/// be RFC 9457 problem details, which the client cannot read.
/// </summary>
public sealed class ApiContractTests : IClassFixture<KebabWebFactory>
{
    private readonly KebabWebFactory _factory;

    public ApiContractTests(KebabWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/xml")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task A_body_in_another_format_is_refused_in_our_error_shape(string contentType)
    {
        var response = await _factory.CreateClient().PostAsync(
            "/api/auth/login",
            new StringContent("{\"email\":\"a\",\"password\":\"b\"}", Encoding.UTF8, contentType));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Contains(contentType, await Error(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_body_with_no_content_type_is_told_which_one_to_send()
    {
        var content = new StringContent("{}");
        content.Headers.ContentType = null;

        var response = await _factory.CreateClient().PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Contains("application/json", await Error(response), StringComparison.Ordinal);
    }

    /// <summary>
    /// Model binding proves the field arrived. The refusal has to name it in the
    /// casing the client sent, or it reads as a fault in some other field.
    /// </summary>
    [Fact]
    public async Task A_missing_required_field_is_named_in_our_error_shape()
    {
        var response = await _factory.CreateClient("dev-reviewer")
            .PostAsJsonAsync("/api/articles/any/approve", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("revisionId", await Error(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unparseable_json_is_refused_rather_than_thrown()
    {
        var response = await _factory.CreateClient("dev-reviewer").PostAsync(
            "/api/articles/any/approve",
            new StringContent("{ not json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await Error(response));
    }

    [Fact]
    public async Task An_unbounded_password_is_refused_before_it_is_checked()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new
        {
            email = "ada@kebab.local",
            password = new string('x', 20_000),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("password", await Error(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_oversized_assignee_list_is_refused()
    {
        var response = await _factory.CreateClient("dev-reviewer").PutAsJsonAsync(
            "/api/reviews/any/assignees",
            new { uids = Enumerable.Range(0, 5_000).Select(index => $"u{index}").ToArray() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("uids", await Error(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_id_longer_than_any_id_is_refused()
    {
        var response = await _factory.CreateClient("dev-reviewer").PostAsJsonAsync(
            "/api/articles/any/approve",
            new { revisionId = new string('r', 20_000) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("revisionId", await Error(response), StringComparison.Ordinal);
    }

    /// <summary>
    /// An enum sent as a number binds to whatever integer arrived. Only a range
    /// check notices, and without one it reaches the ledger.
    /// </summary>
    [Fact]
    public async Task An_undefined_enum_value_is_refused()
    {
        var response = await _factory.CreateClient("dev-reader").PostAsJsonAsync(
            "/api/kb/articles/any/helpfulness",
            new { helpful = false, reason = 99 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("reason", await Error(response), StringComparison.Ordinal);
    }

    /// <summary>Refused on the vocabulary, before the record is even read.</summary>
    [Fact]
    public async Task An_unknown_request_status_is_refused_before_the_lookup()
    {
        var response = await _factory.CreateClient("dev-admin").PostAsJsonAsync(
            "/api/admin/article-requests/does-not-exist/resolve",
            new { status = "not-a-status" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("status", await Error(response), StringComparison.Ordinal);
    }

    private static async Task<string> Error(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.NotNull(body);
        // The whole point: one string under "error", not a problem-details map.
        Assert.False(body!.ContainsKey("title"), "answered with problem details");
        return body["error"]!.GetValue<string>();
    }
}
