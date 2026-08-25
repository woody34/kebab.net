using System.Diagnostics;
using Kebab.Domain;
using Kebab.Infrastructure.AzureBlobs;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Gcs;
using Kebab.Infrastructure.Sql;
using Microsoft.Data.SqlClient;
using Testcontainers.Azurite;
using Testcontainers.MsSql;

namespace Kebab.Api.Tests;

internal static class Docker
{
    public static bool Available()
    {
        try
        {
            var start = new ProcessStartInfo("docker", "info")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(8000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // Best-effort abort of a hung docker CLI.
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public sealed class DockerFactAttribute : SkippableFactAttribute
{
    public DockerFactAttribute()
    {
        if (!Docker.Available())
        {
            Skip = "Docker is not available.";
        }
    }
}

[CollectionDefinition("mssql")]
public sealed class MsSqlCollection : ICollectionFixture<MsSqlFixture>;

public sealed class MsSqlFixture : IAsyncLifetime
{
    private MsSqlContainer? _container;

    public bool Ready { get; private set; }

    public string? Failure { get; private set; }

    public async Task InitializeAsync()
    {
        if (!Docker.Available())
        {
            Failure = "Docker is not available.";
            return;
        }

        try
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
                .Build();
            await _container.StartAsync();
            Ready = true;
        }
        catch (Exception error)
        {
            Failure = error.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public async Task<string> CreateDatabase()
    {
        Assert.True(Ready, Failure);
        var master = _container!.GetConnectionString();
        var name = $"kebab_{Guid.NewGuid():N}";
        await using var connection = new SqlConnection(master);
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"CREATE DATABASE [{name}]";
            await command.ExecuteNonQueryAsync();
        }

        var builder = new SqlConnectionStringBuilder(master) { InitialCatalog = name };
        return builder.ConnectionString;
    }
}

[Collection("mssql")]
public sealed class SqlServerPluginTests(MsSqlFixture sql)
{
    [DockerFact]
    public async Task Sql_inner_stores_match_memory_and_mongo_conformance()
    {
        Skip.If(!sql.Ready, sql.Failure);

        var stores = SqlStores.Connect(await sql.CreateDatabase());
        await RepositoryConformanceTests.ProveArticles(stores.Articles);
        await RepositoryConformanceTests.ProveReviews(stores.Reviews);
        await RepositoryConformanceTests.ProveBookmarks(stores.Bookmarks);
        await RepositoryConformanceTests.ProveVerifications(stores.Verifications);
        await RepositoryConformanceTests.ProveSubscriptions(stores.Subscriptions);
        await RepositoryConformanceTests.ProveFeedback(stores.Feedback);
        await RepositoryConformanceTests.ProveRequests(stores.ArticleRequests);
        await RepositoryConformanceTests.ProveInbox(stores.Inbox);
        await RepositoryConformanceTests.ProveProfiles(stores.Profiles);
        await RepositoryConformanceTests.ProveHelpfulness(stores.Helpfulness);
        await RepositoryConformanceTests.ProvePrints(stores.Prints);
    }

    [DockerFact]
    public async Task Sql_plugin_through_bus_clients_matches_direct_sql_semantics()
    {
        Skip.If(!sql.Ready, sql.Failure);

        var stores = SqlStores.Connect(await sql.CreateDatabase());
        var (bus, plugin) = BusHarness.Start(BusHarness.FromSql(stores));
        using (plugin)
        {
            await RepositoryConformanceTests.ProveArticles(new BusArticleRepository(bus));
            await RepositoryConformanceTests.ProveReviews(new BusReviewRepository(bus));
            await RepositoryConformanceTests.ProveBookmarks(new BusBookmarkRepository(bus));
            await RepositoryConformanceTests.ProveVerifications(new BusVerificationRepository(bus));
            await RepositoryConformanceTests.ProveSubscriptions(new BusSubscriptionRepository(bus));
            await RepositoryConformanceTests.ProveFeedback(new BusFeedbackRepository(bus));
            await RepositoryConformanceTests.ProveRequests(new BusArticleRequestRepository(bus));
            await RepositoryConformanceTests.ProveInbox(new BusNotificationRepository(bus));
            await RepositoryConformanceTests.ProveProfiles(new BusProfileRepository(bus));
            await RepositoryConformanceTests.ProveHelpfulness(new BusHelpfulnessRepository(bus));
            await RepositoryConformanceTests.ProvePrints(new BusPrintAuditRepository(bus));
        }
    }
}

[CollectionDefinition("azurite")]
public sealed class AzuriteCollection : ICollectionFixture<AzuriteFixture>;

public sealed class AzuriteFixture : IAsyncLifetime
{
    private AzuriteContainer? _container;

    public bool Ready { get; private set; }

    public string? Failure { get; private set; }

    public string ConnectionString => _container!.GetConnectionString();

    public async Task InitializeAsync()
    {
        if (!Docker.Available())
        {
            Failure = "Docker is not available.";
            return;
        }

        try
        {
            _container = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.35.0")
                .WithCommand("--skipApiVersionCheck")
                .Build();
            await _container.StartAsync();
            Ready = true;
        }
        catch (Exception error)
        {
            Failure = error.Message;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

[Collection("azurite")]
public sealed class AzureBlobPluginTests(AzuriteFixture azurite)
{
    [DockerFact]
    public async Task Azure_blob_object_store_round_trips_bytes_and_misses_are_null()
    {
        Skip.If(!azurite.Ready, azurite.Failure);

        IObjectStore objects = new AzureBlobObjectStore(azurite.ConnectionString, $"kebab-{Guid.NewGuid():N}"[..32]);
        var store = new BusAssetStore(objects, "/assets");

        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);
        Assert.True(stored.IsOk, stored.Error?.Message);
        Assert.Equal("/assets/slug/rev-1/01-list.png", stored.Value);

        var fetched = await store.Get("slug/rev-1/01-list.png");
        Assert.True(fetched.IsOk);
        Assert.Equal(new byte[] { 1, 2, 3 }, fetched.Value);

        var missing = await store.Get("slug/rev-1/absent.png");
        Assert.True(missing.IsOk);
        Assert.Null(missing.Value);

        var refused = await store.Put("../escape.png", [9]);
        Assert.False(refused.IsOk);
    }
}

public sealed class GcsUnreachableTests
{
    [Fact]
    public async Task Put_against_a_closed_gcs_endpoint_is_a_backend_failure()
    {
        IObjectStore objects = new GcsObjectStore("kebab", "kebab", "http://127.0.0.1:1");
        var store = new BusAssetStore(objects, "/assets");

        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);

        Assert.False(stored.IsOk);
        Assert.IsType<PortError.Backend>(stored.Error);
    }
}

public sealed class AzureBlobUnreachableTests
{
    [Fact]
    public async Task Put_against_a_closed_blob_endpoint_is_a_backend_failure()
    {
        IObjectStore objects = new AzureBlobObjectStore(
            "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;"
            + "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;"
            + "BlobEndpoint=http://127.0.0.1:1/devstoreaccount1;",
            "kebab");
        var store = new BusAssetStore(objects, "/assets");

        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);

        Assert.False(stored.IsOk);
        Assert.IsType<PortError.Backend>(stored.Error);
    }
}
