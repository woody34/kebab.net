using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Kebab.Api.Tests;

public sealed class KebabWebFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Environment.SetEnvironmentVariable("KEBAB_INGEST_TOKEN", "dev-ingest-token");
        Environment.SetEnvironmentVariable("KEBAB_PUBLISH_TOKEN", "dev-publish-token");
        Environment.SetEnvironmentVariable("KEBAB_AUTH", "static");
        Environment.SetEnvironmentVariable("KEBAB_REPOSITORY", "memory");
        Environment.SetEnvironmentVariable("KEBAB_DEV_TOKENS",
            """{"dev-reader":{"uid":"u1","name":"Rhea","roles":["Reader"]},"dev-reviewer":{"uid":"u2","name":"Rae","roles":["Reviewer"]},"dev-admin":{"uid":"u3","name":"Ada","roles":["Admin"]}}""");
        builder.UseEnvironment("Development");
    }
}
