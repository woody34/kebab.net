using System.Net.Http.Headers;
using System.Net.Http.Json;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.MemoryAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Kebab.Api.Tests;

public sealed class KebabWebFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        Harden(builder, HermeticSettings());
    }

    /// <summary>
    /// Applies the settings twice on purpose: UseSetting lands in host
    /// configuration before Program's top-level statements read
    /// builder.Configuration (and .env never overrides an already-configured
    /// key), while the appended in-memory collection wins every lookup made
    /// after the host is built — including over real environment variables.
    /// </summary>
    internal static void Harden(IWebHostBuilder builder, Dictionary<string, string?> settings)
    {
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(settings));
    }

    /// <summary>
    /// A client holding a real reader session. Media needs one now, and most
    /// suites that fetch an asset are testing something else about it.
    /// </summary>
    public Task<HttpClient> CreateReaderClient() =>
        CreateSignedInClient("rhea@kebab.local", "reader");

    /// <summary>A client holding a real session for one of the demo accounts.</summary>
    public async Task<HttpClient> CreateSignedInClient(string email, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>One client helper for every suite: attach a bearer or stay anonymous.</summary>
    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    /// <summary>
    /// Fully specifies every KEBAB_* key the app reads, appended after the
    /// program's own sources so it overrides both real environment variables
    /// and any developer .env in the repository. An empty string means
    /// "absent": Program treats blank configuration values as unset, so tests
    /// exercise built-in defaults deterministically. No process-global state
    /// is touched, which keeps parallel test hosts isolated.
    /// </summary>
    internal static Dictionary<string, string?> HermeticSettings(
        string ingestToken = "dev-ingest-token",
        string publishToken = "dev-publish-token") => new()
        {
            ["KEBAB_INGEST_TOKEN"] = ingestToken,
            ["KEBAB_PUBLISH_TOKEN"] = publishToken,
            ["KEBAB_AUTH"] = "",
            ["KEBAB_AUTH_PLUGIN"] = "",
            ["KEBAB_DEV_TOKENS"] = MemoryAuthAccounts.TokenMap,
            ["KEBAB_SESSION_SECRET"] = "kebab-test-session-secret-change-me!!",
            ["KEBAB_TRUSTED_PROXIES"] = "",
            ["KEBAB_REPOSITORY"] = "",
            ["KEBAB_DATA_PLUGIN"] = "",
            ["KEBAB_OBJECT_PLUGIN"] = "",
            ["KEBAB_PLUGIN_DIR"] = "",
            ["KEBAB_BUS"] = "loopback",
            ["KEBAB_NATS_URL"] = "",
            ["KEBAB_ASSET_DIR"] = "",
            ["KEBAB_ASSET_BASE_URL"] = "/assets",
            ["KEBAB_TENANT_APP_TITLE"] = "",
            ["KEBAB_TENANT_LOGO_TEXT"] = "",
            ["KEBAB_TENANT_DOC_ID_PREFIX"] = "",
            ["KEBAB_TENANT_SUPPORT_CONTACT"] = "",
            ["KEBAB_TENANT_THEME"] = "",
            ["KEBAB_TENANT_THEME_LIGHT"] = "",
            ["KEBAB_TENANT_THEME_DARK"] = "",
            ["KEBAB_MERGE_MIN_APPROVALS"] = "",
            ["KEBAB_MERGE_BLOCK_ON_CHANGES"] = "",
            ["KEBAB_JWT_SECRET"] = "",
            ["KEBAB_JWT_ROLES_CLAIM"] = "",
            ["KEBAB_JWT_ROLE_MAP"] = "",
            ["KEBAB_MONGO_URL"] = "",
            ["KEBAB_MONGO_DATABASE"] = "",
            ["KEBAB_SQLSERVER_CONNECTION"] = "",
            ["KEBAB_ASSET_STORE"] = "",
            ["KEBAB_AZURE_BLOB_CONNECTION"] = "",
            ["KEBAB_AZURE_BLOB_CONTAINER"] = "",
            ["KEBAB_GCS_ENDPOINT"] = "",
            ["KEBAB_GCS_PROJECT"] = "",
            ["KEBAB_GCS_BUCKET"] = "",
            ["KEBAB_BETTER_AUTH_URL"] = "",
            ["KEBAB_BETTER_AUTH_DEMO"] = "",
            ["KEBAB_ENTRA_DEMO"] = "",
            ["KEBAB_NOTIFICATION_CATALOG"] = "",
            ["KEBAB_STANDARDS_REGISTRY"] = "",
        };
}
