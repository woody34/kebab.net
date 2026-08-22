using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Kebab.Api.Tests;

public sealed class UnconfiguredTokenTests : IClassFixture<UnconfiguredWebFactory>
{
    private readonly HttpClient _client;

    public UnconfiguredTokenTests(UnconfiguredWebFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Ingest_returns_unavailable_when_the_token_is_not_configured()
    {
        var response = await _client.PostAsJsonAsync("/api/ingest", new { title = "x" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Publish_returns_unavailable_when_the_token_is_not_configured()
    {
        var response = await _client.PostAsJsonAsync("/api/publish", new { articleId = "a", revisionId = "r" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}

/// <summary>
/// Hermetic host with both machine tokens blanked — even a developer .env with
/// real tokens on disk must not reconfigure ingest or publish.
/// </summary>
public sealed class UnconfiguredWebFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings(ingestToken: "", publishToken: ""));
    }
}
