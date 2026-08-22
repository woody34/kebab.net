using EphemeralMongo;
using Kebab.Domain;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using MongoDB.Driver;

namespace Kebab.Api.Tests;

/// <summary>
/// Both adapters must be indistinguishable: unique slug on create, whole-aggregate
/// replace on save, and stable listing order. Mongo is started in-process so the
/// suite is a real conformance check, not a skipped placeholder.
/// </summary>
public sealed class RepositoryConformanceTests
{
    [Fact]
    public async Task In_memory_and_mongo_article_repositories_are_indistinguishable()
    {
        await ProveArticles(new InMemoryArticleRepository());

        using var runner = await MongoRunner.RunAsync();
        var database = new MongoClient(runner.ConnectionString).GetDatabase($"kebab-parity-{Guid.NewGuid():N}");
        await ProveArticles(new MongoArticleRepository(database));
    }

    [Fact]
    public async Task In_memory_and_mongo_review_and_record_stores_are_indistinguishable()
    {
        await ProveReviews(new InMemoryReviewRepository());
        await ProveBookmarks(new InMemoryBookmarkRepository());
        await ProveVerifications(new InMemoryVerificationRepository());

        using var runner = await MongoRunner.RunAsync();
        var database = new MongoClient(runner.ConnectionString).GetDatabase($"kebab-records-{Guid.NewGuid():N}");
        await ProveReviews(new MongoReviewRepository(database));
        await ProveBookmarks(new MongoBookmarkRepository(database));
        await ProveVerifications(new MongoVerificationRepository(database));
    }

    private static async Task ProveArticles(IArticleRepository repository)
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
        Assert.Empty((await repository.FindPublished()).Value!);
    }

    private static async Task ProveReviews(IReviewRepository repository)
    {
        var article = Seed("review-parity", "Review parity");
        var added = article.AddRevision(
            new NewRevision(
                "rev-1",
                "# Review",
                "run-1",
                null,
                [],
                [],
                [],
                [],
                [],
                "2026-01-01T00:00:00.000Z",
                "docs-pipeline"),
            new Actor("docs-pipeline", "Docs pipeline", [Role.Admin]));
        Assert.True(added.IsOk);

        var review = new Review
        {
            Id = Guid.NewGuid().ToString(),
            ArticleId = article.Id,
            Slug = article.Slug,
            HeadRevisionId = "rev-1",
            CommitRevisionIds = ["rev-1"],
            CreatedAt = "2026-01-01T00:00:00.000Z",
            CreatedBy = "docs-pipeline",
        };
        Assert.True((await repository.Save(review)).IsOk);
        Assert.Equal(review.Id, (await repository.FindByArticleId(article.Id)).Value!.Id);
        Assert.Equal(review.Id, (await repository.FindOpenByArticle(article.Id, article)).Value!.Id);
        Assert.Equal(review.Id, (await repository.ListByArticle(article.Id)).Value![0].Id);
    }

    private static async Task ProveBookmarks(IBookmarkRepository repository)
    {
        var bookmark = Bookmark.Save("u1", "alpha-slug", "2026-01-01T00:00:00.000Z");
        Assert.True((await repository.Save(bookmark)).IsOk);
        Assert.Equal("alpha-slug", (await repository.Find("u1", "alpha-slug")).Value!.Slug);
        Assert.Equal("alpha-slug", (await repository.ListSaved("u1")).Value![0].Slug);

        bookmark.Redact("2026-01-02T00:00:00.000Z");
        Assert.True((await repository.Save(bookmark)).IsOk);
        Assert.NotNull((await repository.Find("u1", "alpha-slug")).Value);
        Assert.Empty((await repository.ListSaved("u1")).Value!);
    }

    private static async Task ProveVerifications(IVerificationRepository repository)
    {
        Assert.True((await repository.Record(new VerificationEntry("alpha-slug", VerificationOutcome.Passed, "run-1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Record(new VerificationEntry("alpha-slug", VerificationOutcome.Failed, "run-2", "2026-01-01T00:00:01.000Z"))).IsOk);
        var latest = (await repository.FindBySlug("alpha-slug")).Value!;
        Assert.Equal(VerificationOutcome.Failed, latest.Outcome);
        Assert.Equal("run-2", latest.RunId);
    }

    private static Article Seed(string slug, string title) =>
        new(Guid.NewGuid().ToString(), slug, "incident-reporting", title);
}
