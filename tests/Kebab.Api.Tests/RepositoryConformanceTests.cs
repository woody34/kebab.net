using Kebab.Domain;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using MongoDB.Driver;

namespace Kebab.Api.Tests;

/// <summary>
/// Both adapters must be indistinguishable: unique slug on create, whole-aggregate
/// replace on save, and stable listing order. Mongo runs when a server is configured
/// so a third-party adapter can use the same suite as a conformance check.
/// </summary>
public sealed class RepositoryConformanceTests
{
    [Fact]
    public async Task In_memory_article_repository_honors_port_semantics()
    {
        await Prove(new InMemoryArticleRepository());
    }

    [Fact]
    public async Task Mongo_article_repository_matches_in_memory_when_configured()
    {
        var url = Environment.GetEnvironmentVariable("KEBAB_MONGO_URL");
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        var database = new MongoClient(url).GetDatabase($"kebab-parity-{Guid.NewGuid():N}");
        await Prove(new MongoArticleRepository(database));
    }

    private static async Task Prove(IArticleRepository repository)
    {
        var first = Seed("alpha-slug", "Alpha");
        var second = Seed("beta-slug", "Beta");
        Assert.True((await repository.Create(first)).IsOk);
        Assert.True((await repository.Create(second)).IsOk);

        var conflict = await repository.Create(Seed("alpha-slug", "Other"));
        Assert.IsType<PortError.SlugConflict>(conflict.Error);

        var found = await repository.FindBySlug("beta-slug");
        Assert.Equal(second.Id, found.Value!.Id);
        Assert.Equal(second.Id, (await repository.FindById(second.Id)).Value!.Id);

        var added = first.AddRevision(
            new NewRevision(
                "rev-1",
                "# Alpha",
                "run-1",
                null,
                ["tag"],
                [],
                ["alpha-slug/rev-1/a.png"],
                [],
                [],
                "2026-01-01T00:00:00.000Z",
                "docs-pipeline"),
            new Actor("docs-pipeline", "Docs pipeline", [Role.Admin]));
        Assert.True(added.IsOk);
        Assert.True((await repository.Save(first)).IsOk);

        var reloaded = (await repository.FindById(first.Id)).Value!;
        Assert.Equal("rev-1", reloaded.Revisions()[0].Id);
        Assert.Equal(ArticleStatus.InReview, reloaded.Revisions()[0].Status);

        var inReview = (await repository.FindByRevisionStatus(ArticleStatus.InReview)).Value!;
        Assert.Equal(new[] { "alpha-slug" }, inReview.Select(article => article.Slug).ToArray());

        var published = (await repository.FindPublished()).Value!;
        Assert.Empty(published);
    }

    private static Article Seed(string slug, string title) =>
        new(Guid.NewGuid().ToString(), slug, "incident-reporting", title);
}
