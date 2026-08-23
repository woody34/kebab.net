using EphemeralMongo;
using Kebab.Domain;
using Kebab.Infrastructure.Memory;
using Kebab.Infrastructure.Mongo;
using MongoDB.Driver;

namespace Kebab.Api.Tests;

/// <summary>One mongod for the whole conformance collection (T8).</summary>
public sealed class MongoFixture : IAsyncLifetime
{
    private IMongoRunner? _runner;

    public async Task InitializeAsync() => _runner = await MongoRunner.RunAsync();

    public Task DisposeAsync()
    {
        _runner?.Dispose();
        return Task.CompletedTask;
    }

    public IMongoDatabase Database(string prefix) =>
        new MongoClient(_runner!.ConnectionString).GetDatabase($"{prefix}-{Guid.NewGuid():N}");
}

[CollectionDefinition("mongo")]
public sealed class MongoCollection : ICollectionFixture<MongoFixture>;

/// <summary>
/// Both adapters must be indistinguishable: unique slug on create AND save,
/// whole-aggregate replace, detached results, miss semantics, and stable
/// newest-first listing order. Mongo runs in-process so this is a real
/// conformance check, not a skipped placeholder.
/// </summary>
[Collection("mongo")]
public sealed class RepositoryConformanceTests
{
    private readonly MongoFixture _mongo;

    public RepositoryConformanceTests(MongoFixture mongo) => _mongo = mongo;

    [Fact]
    public async Task In_memory_and_mongo_article_repositories_are_indistinguishable()
    {
        await ProveArticles(new InMemoryArticleRepository());

        var database = _mongo.Database("kebab-parity");
        await MongoIndexes.EnsureAsync(database);
        await ProveArticles(new MongoArticleRepository(database));
    }

    [Fact]
    public async Task In_memory_and_mongo_review_and_record_stores_are_indistinguishable()
    {
        await ProveReviews(new InMemoryReviewRepository());
        await ProveBookmarks(new InMemoryBookmarkRepository());
        await ProveVerifications(new InMemoryVerificationRepository());
        await ProveSubscriptions(new InMemorySubscriptionRepository());
        await ProveFeedback(new InMemoryFeedbackRepository());
        await ProveRequests(new InMemoryArticleRequestRepository());
        await ProveInbox(new InMemoryNotificationRepository());
        await ProveProfiles(new InMemoryProfileRepository());
        await ProveHelpfulness(new InMemoryHelpfulnessRepository());
        await ProvePrints(new InMemoryPrintAuditRepository());

        var database = _mongo.Database("kebab-records");
        await MongoIndexes.EnsureAsync(database);
        await ProveReviews(new MongoReviewRepository(database));
        await ProveBookmarks(new MongoBookmarkRepository(database));
        await ProveVerifications(new MongoVerificationRepository(database));
        await ProveSubscriptions(new MongoSubscriptionRepository(database));
        await ProveFeedback(new MongoFeedbackRepository(database));
        await ProveRequests(new MongoArticleRequestRepository(database));
        await ProveInbox(new MongoNotificationRepository(database));
        await ProveProfiles(new MongoProfileRepository(database));
        await ProveHelpfulness(new MongoHelpfulnessRepository(database));
        await ProvePrints(new MongoPrintAuditRepository(database));
    }

    internal static async Task ProveArticles(IArticleRepository repository)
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

        // Misses are null results, not errors.
        var missingById = await repository.FindById("missing-id");
        Assert.True(missingById.IsOk);
        Assert.Null(missingById.Value);
        var missingBySlug = await repository.FindBySlug("missing-slug");
        Assert.True(missingBySlug.IsOk);
        Assert.Null(missingBySlug.Value);

        // Save of a never-created aggregate upserts it...
        var lateArrival = Seed("gamma-slug", "Gamma");
        Assert.True((await repository.Save(lateArrival)).IsOk);
        Assert.Equal(lateArrival.Id, (await repository.FindBySlug("gamma-slug")).Value!.Id);

        // ...but never under a slug another article owns.
        var saveConflict = await repository.Save(Seed("alpha-slug", "Impostor"));
        Assert.IsType<PortError.SlugConflict>(saveConflict.Error);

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

    internal static async Task ProveReviews(IReviewRepository repository)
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

        var review = Review.Open(
            Guid.NewGuid().ToString(),
            article.Id,
            article.Slug,
            null,
            "rev-1",
            "2026-01-01T00:00:00.000Z",
            "docs-pipeline");
        Assert.True((await repository.Save(review)).IsOk);
        Assert.Equal(review.Id, (await repository.FindByArticleId(article.Id)).Value!.Id);
        Assert.Equal(review.Id, (await repository.FindOpenByArticle(article)).Value!.Id);
        Assert.Equal(review.Id, (await repository.ListByArticle(article.Id)).Value![0].Id);
        Assert.Null((await repository.FindByArticleId("missing-article")).Value);
    }

    internal static async Task ProveBookmarks(IBookmarkRepository repository)
    {
        Assert.True((await repository.Save(Bookmark.Place("u1", "oldest-slug", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Bookmark.Place("u1", "newest-slug", "2026-01-03T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Bookmark.Place("u1", "middle-slug", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal(
            ["newest-slug", "middle-slug", "oldest-slug"],
            (await repository.ListSaved("u1")).Value!.Select(bookmark => bookmark.Slug).ToArray());
        Assert.Null((await repository.Find("u1", "missing-slug")).Value);

        // Results are detached: mutating what Find handed out changes nothing
        // until Save is called with it.
        var held = (await repository.Find("u1", "oldest-slug")).Value!;
        held.Redact("2026-01-04T00:00:00.000Z");
        Assert.Equal(3, (await repository.ListSaved("u1")).Value!.Count);
        Assert.True((await repository.Save(held)).IsOk);
        Assert.Equal(2, (await repository.ListSaved("u1")).Value!.Count);
        Assert.NotNull((await repository.Find("u1", "oldest-slug")).Value);
    }

    internal static async Task ProveVerifications(IVerificationRepository repository)
    {
        Assert.True((await repository.Record(new VerificationEntry("alpha-slug", VerificationOutcome.Passed, "run-1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Record(new VerificationEntry("alpha-slug", VerificationOutcome.Failed, "run-2", "2026-01-01T00:00:01.000Z"))).IsOk);
        Assert.True((await repository.Record(new VerificationEntry("beta-slug", VerificationOutcome.Passed, "run-2", "2026-01-01T00:00:02.000Z"))).IsOk);
        var found = await repository.FindBySlug("alpha-slug");
        Assert.True(found.IsOk, found.Error?.Message);
        Assert.NotNull(found.Value);
        Assert.Equal(VerificationOutcome.Failed, found.Value!.Outcome);
        Assert.Equal("run-2", found.Value.RunId);

        var batched = await repository.FindBySlugs(["alpha-slug", "beta-slug", "missing-slug"]);
        Assert.True(batched.IsOk, batched.Error?.Message);
        Assert.Equal(2, batched.Value!.Count);
        Assert.Equal(VerificationOutcome.Failed, batched.Value["alpha-slug"].Outcome);
        Assert.Equal(VerificationOutcome.Passed, batched.Value["beta-slug"].Outcome);
        Assert.False(batched.Value.ContainsKey("missing-slug"));
    }

    internal static async Task ProveSubscriptions(ISubscriptionRepository repository)
    {
        Assert.True((await repository.Save(CategorySubscription.Follow("u1", "ops", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(CategorySubscription.Follow("u1", "clinical", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal("ops", (await repository.Find("u1", "ops")).Value!.Category);
        Assert.Null((await repository.Find("u1", "missing")).Value);
        Assert.Equal("u1", (await repository.ListFollowers("ops")).Value![0].Uid);
        Assert.Equal(
            ["clinical", "ops"],
            (await repository.ListFollowed("u1")).Value!.Select(subscription => subscription.Category).ToArray());

        var follow = (await repository.Find("u1", "ops")).Value!;
        follow.Redact("2026-01-03T00:00:00.000Z");
        Assert.True((await repository.Save(follow)).IsOk);
        Assert.Equal(["clinical"], (await repository.ListFollowed("u1")).Value!.Select(subscription => subscription.Category).ToArray());
    }

    internal static async Task ProveFeedback(IFeedbackRepository repository)
    {
        Assert.True((await repository.Save(Feedback("f1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Feedback("f2", "2026-01-03T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Feedback("f3", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal(
            ["f2", "f3", "f1"],
            (await repository.ListForTriage()).Value!.Select(item => item.Id).ToArray());
        Assert.Equal("too long", (await repository.FindById("f1")).Value!.Message);
        Assert.Null((await repository.FindById("missing")).Value);

        var item = (await repository.FindById("f1")).Value!;
        item.Redact("2026-01-04T00:00:00.000Z");
        Assert.True((await repository.Save(item)).IsOk);
        var stored = (await repository.FindById("f1")).Value!;
        Assert.Equal(string.Empty, stored.Message);
        Assert.NotNull(stored.RedactedAt);
    }

    internal static async Task ProveRequests(IArticleRequestRepository repository)
    {
        Assert.True((await repository.Save(Request("q1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Request("q2", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal(
            ["q2", "q1"],
            (await repository.ListForTriage()).Value!.Select(item => item.Id).ToArray());
        Assert.Null((await repository.FindById("missing")).Value);

        var item = (await repository.FindById("q1")).Value!;
        item.StartTriage("u3", "a1");
        item.Fulfil();
        Assert.True((await repository.Save(item)).IsOk);
        Assert.Equal(ArticleRequestStatus.Fulfilled, (await repository.FindById("q1")).Value!.Status);
        Assert.Equal("q1", (await repository.ListForArticle("a1")).Value![0].Id);
    }

    internal static async Task ProveInbox(INotificationRepository repository)
    {
        Assert.True((await repository.Save(Inbox("n1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Inbox("n2", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal("Published", (await repository.FindById("n1")).Value!.Summary);
        Assert.Null((await repository.FindById("missing")).Value);
        Assert.Equal(
            ["n2", "n1"],
            (await repository.ListInbox("u1")).Value!.Select(item => item.Id).ToArray());

        var item = (await repository.FindById("n1")).Value!;
        item.Redact("2026-01-03T00:00:00.000Z");
        Assert.True((await repository.Save(item)).IsOk);
        Assert.Equal(["n2"], (await repository.ListInbox("u1")).Value!.Select(row => row.Id).ToArray());
    }

    internal static async Task ProveProfiles(IProfileRepository repository)
    {
        var profile = UserProfile.New("u1", "Rhea");
        profile.Credentials = "RN";
        Assert.True((await repository.Save(profile)).IsOk);
        Assert.Equal("RN", (await repository.FindByUid("u1")).Value!.Credentials);
        Assert.Null((await repository.FindByUid("missing")).Value);

        // Detached: a mutation on the fetched profile is invisible until saved.
        var held = (await repository.FindByUid("u1")).Value!;
        held.Credentials = "MD";
        Assert.Equal("RN", (await repository.FindByUid("u1")).Value!.Credentials);
        Assert.True((await repository.Save(held)).IsOk);
        Assert.Equal("MD", (await repository.FindByUid("u1")).Value!.Credentials);

        held.Redact("2026-01-02T00:00:00.000Z");
        Assert.True((await repository.Save(held)).IsOk);
        Assert.Null((await repository.FindByUid("u1")).Value);
    }

    internal static async Task ProveHelpfulness(IHelpfulnessRepository repository)
    {
        Assert.True((await repository.Record(Vote("h1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Record(Vote("h2", "2026-01-02T00:00:00.000Z"))).IsOk);
        var listed = (await repository.ListForSlug("alpha-slug")).Value!;
        Assert.Equal(["h2", "h1"], listed.Select(vote => vote.Id).ToArray());
        Assert.Equal(UnhelpfulReason.Confusing, listed[1].Reason);
    }

    internal static async Task ProvePrints(IPrintAuditRepository repository)
    {
        Assert.True((await repository.Record(Print("p1", "2026-01-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Record(Print("p2", "2026-01-02T00:00:00.000Z"))).IsOk);
        Assert.Equal(
            ["p2", "p1"],
            (await repository.ListForArticle("a1")).Value!.Select(entry => entry.Id).ToArray());
    }

    private static Article Seed(string slug, string title) =>
        new(Guid.NewGuid().ToString(), slug, "incident-reporting", title);

    private static ArticleFeedback Feedback(string id, string at) =>
        ArticleFeedback.New(id, "alpha-slug", "a1", "r1", "too long", "u1", "Rhea", at);

    private static ArticleRequest Request(string id, string at) =>
        ArticleRequest.New(id, "filing", "How do I file?", "nights", "u1", "Rhea", at);

    private static InboxNotification Inbox(string id, string at) =>
        InboxNotification.New(id, "u1", NotificationKind.ReleasePublished, "a1", "alpha-slug", "Reporting", "Published", at);

    private static HelpfulnessVote Vote(string id, string at) =>
        new(id, "alpha-slug", "a1", "r1", false, UnhelpfulReason.Confusing, "u1", "Rhea", at);

    private static PrintAudit Print(string id, string at) =>
        new(id, "a1", "r1", DistributionKind.Print, "u1", "Rhea", at);
}
