using Kebab.Domain;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using MongoDB.Driver;

namespace Kebab.Api.Tests;

public sealed class ArticleRepositoryParityTests
{
    [Fact]
    public async Task In_memory_repository_creates_finds_and_reports_slug_conflicts()
    {
        await ProveIdenticalBehavior(new InMemoryArticleRepository());
    }

    [Fact]
    public async Task Mongo_repository_matches_in_memory_when_a_server_is_configured()
    {
        var url = Environment.GetEnvironmentVariable("KEBAB_MONGO_URL");
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        var database = new MongoClient(url).GetDatabase($"kebab-parity-{Guid.NewGuid():N}");
        await ProveIdenticalBehavior(new MongoArticleRepository(database));
    }

    private static async Task ProveIdenticalBehavior(IArticleRepository repository)
    {
        var first = new Article(Guid.NewGuid().ToString(), "reporting-an-incident", "incident-reporting", "Reporting");
        var created = await repository.Create(first);
        Assert.True(created.IsOk);

        var found = await repository.FindBySlug("reporting-an-incident");
        Assert.Equal(first.Id, found.Value!.Id);

        var conflict = await repository.Create(
            new Article(Guid.NewGuid().ToString(), "reporting-an-incident", "incident-reporting", "Other"));
        Assert.IsType<PortError.SlugConflict>(conflict.Error);

        var listed = await repository.FindPublished();
        Assert.True(listed.IsOk);
        Assert.Empty(listed.Value!);
    }
}
