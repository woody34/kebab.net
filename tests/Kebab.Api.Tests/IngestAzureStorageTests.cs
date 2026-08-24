using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Kebab.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kebab.Api.Tests;

/// <summary>
/// Polish posts capture zips at /api/ingest. When compose selects the azure
/// object plugin and Azurite is down, the client must see why — not a bare
/// "Storage failure".
/// </summary>
public sealed class UnreachableAzureIngestTests
{
    [Fact]
    public async Task Zip_ingest_names_a_closed_blob_store_so_polish_can_see_azurite_is_down()
    {
        using var factory = new UnreachableAzureWebFactory();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ingest")
        {
            Content = new ByteArrayContent(ZipBuilder.CaptureZip("azurite-down")),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-ingest-token");

        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.StartsWith(
            "Storage failure:",
            body!["error"]!.GetValue<string>(),
            StringComparison.Ordinal);
    }
}

public sealed class UnreachableAzureWebFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_OBJECT_PLUGIN"] = "azure";
        settings["KEBAB_AZURE_BLOB_CONNECTION"] =
            "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;"
            + "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;"
            + "BlobEndpoint=http://127.0.0.1:1/devstoreaccount1;";
        settings["KEBAB_AZURE_BLOB_CONTAINER"] = "kebab";
        KebabWebFactory.Harden(builder, settings);
    }
}
