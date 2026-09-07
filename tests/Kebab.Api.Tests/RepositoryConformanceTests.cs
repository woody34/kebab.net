using Kebab.Domain;
using Kebab.Infrastructure.Memory;

namespace Kebab.Api.Tests;

/// <summary>
/// Unique slug on create AND save, whole-aggregate replace, detached results,
/// miss semantics, and stable newest-first listing order.
/// </summary>
public sealed class RepositoryConformanceTests
{
    [Fact]
    public async Task In_memory_article_repository_round_trips()
    {
        await ProveArticles(new InMemoryArticleRepository());
    }

    [Fact]
    public async Task In_memory_review_and_record_stores_round_trip()
    {
        await ProveReviews(new InMemoryReviewRepository());
        await ProvePatches(new InMemoryArticleRepository(), new InMemoryReviewRepository());
        await ProveBookmarks(new InMemoryBookmarkRepository());
        await ProveVerifications(new InMemoryVerificationRepository());
        await ProveSubscriptions(new InMemorySubscriptionRepository());
        await ProveFeedback(new InMemoryFeedbackRepository());
        await ProveRequests(new InMemoryArticleRequestRepository());
        await ProveInbox(new InMemoryNotificationRepository());
        await ProveMarkAllRead(new InMemoryNotificationRepository());
        await ProveProfiles(new InMemoryProfileRepository());
        await ProveHelpfulness(new InMemoryHelpfulnessRepository());
        await ProvePrints(new InMemoryPrintAuditRepository());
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

    /// <summary>
    /// Marking a whole inbox read moves this reader's unread rows and nothing
    /// else, keeps the time an already-read row was first read, and is
    /// idempotent — whether a store sweeps in one write or falls back to
    /// writing each row.
    /// </summary>
    internal static async Task ProveMarkAllRead(INotificationRepository repository)
    {
        // Its own recipients, so the sweep is independent of whatever else the
        // store already holds when this runs.
        const string reader = "sweep-reader";
        const string bystander = "sweep-bystander";

        Assert.True((await repository.Save(Notice("m1", reader, "2026-03-01T00:00:00.000Z"))).IsOk);
        Assert.True((await repository.Save(Notice("m2", reader, "2026-03-02T00:00:00.000Z"))).IsOk);

        var alreadyRead = Notice("m3", reader, "2026-03-03T00:00:00.000Z");
        alreadyRead.MarkRead("2026-03-03T01:00:00.000Z");
        Assert.True((await repository.Save(alreadyRead)).IsOk);
        Assert.True((await repository.Save(Notice("m4", bystander, "2026-03-04T00:00:00.000Z"))).IsOk);

        var swept = await repository.MarkAllRead(reader, "2026-04-01T00:00:00.000Z");
        Assert.True(swept.IsOk);
        Assert.Equal(2, swept.Value);

        var mine = (await repository.ListInbox(reader)).Value!;
        Assert.All(mine, item => Assert.False(item.IsUnread()));
        // An already-read row keeps the time it was first read.
        Assert.Equal("2026-03-03T01:00:00.000Z", mine.Single(item => item.Id == "m3").ReadAt);
        Assert.True((await repository.ListInbox(bystander)).Value!.Single().IsUnread());

        // Nothing left unread, so a second sweep moves nothing.
        Assert.Equal(0, (await repository.MarkAllRead(reader, "2026-04-02T00:00:00.000Z")).Value);
    }

    /// <summary>
    /// A patch has to describe a change completely, because a store applies it
    /// to what it already holds rather than taking the caller's entity. The
    /// property that catches an incomplete change set is that patching and
    /// saving reach the same stored record, so that is what this asserts —
    /// against a store that patches natively and, through the default, one
    /// that does not.
    /// </summary>
    internal static async Task ProvePatches(IArticleRepository articles, IReviewRepository reviews)
    {
        var patched = await Ingested(articles, "patched-slug", "Patched");
        var saved = await Ingested(articles, "saved-slug", "Saved");

        // Publishing an in-review head is two transitions, so the change set
        // carries two audit entries. Reporting only the last would lose one.
        Drive(patched);
        Drive(saved);
        Assert.True((await articles.Update(patched)).IsOk);
        Assert.True((await articles.Save(saved)).IsOk);

        var storedPatch = (await articles.FindById(patched.Id)).Value!;
        var storedSave = (await articles.FindById(saved.Id)).Value!;
        Assert.Equal(Shape(storedSave), Shape(storedPatch));

        Assert.Equal("rev-1", storedPatch.PublishedRevisionId);
        Assert.Equal(ArticleStatus.Published, storedPatch.Revisions()[0].Status);
        Assert.NotNull(storedPatch.Revisions()[0].Version);
        // The body was never on the wire, so a patch must have left it alone.
        Assert.Equal(Body, storedPatch.Revisions()[0].Body);
        Assert.Equal(3, storedPatch.Audit().Count);

        // A record that was never stored is an error, not a silent insert.
        var orphan = Seed("orphan-slug", "Orphan");
        Assert.False((await articles.Patch(orphan, new ArticlePatch(null, [], [], []))).IsOk);
        Assert.Null((await articles.FindBySlug("orphan-slug")).Value);

        await ProveReviewPatches(reviews, storedPatch);
    }

    private static async Task ProveReviewPatches(IReviewRepository reviews, Article article)
    {
        var review = Review.Open(
            Guid.NewGuid().ToString(),
            article.Id,
            article.Slug,
            null,
            "rev-1",
            "2026-01-01T00:00:00.000Z",
            "docs-pipeline");
        review.RecordVerdict(new Verdict(
            VerdictType.Comment,
            new Actor("u1", "Rhea", [Role.Reviewer]),
            "rev-1",
            "first",
            "2026-01-01T00:00:00.000Z"));
        Assert.True((await reviews.Update(review)).IsOk);

        // Nothing that has not been stored reports a change, so Update always
        // falls through to a whole-record write for a new record however much
        // was done to it first.
        Assert.Null(review.Changes());
        Assert.Null(Seed("never-stored", "Never stored").Changes());

        var reloaded = (await reviews.FindByArticleId(article.Id)).Value!;
        reloaded.AssignReviewers(["u2", "u3"]);
        reloaded.RecordVerdict(new Verdict(
            VerdictType.Approve,
            new Actor("u2", "Rae", [Role.Reviewer]),
            "rev-1",
            null,
            "2026-01-02T00:00:00.000Z"));
        Assert.True((await reviews.Update(reloaded)).IsOk);

        var stored = (await reviews.FindByArticleId(article.Id)).Value!;
        Assert.Equal(["u2", "u3"], stored.Assignees);
        // The earlier verdict was never re-sent, so it must still be there.
        Assert.Equal(
            [VerdictType.Comment, VerdictType.Approve],
            stored.Verdicts.Select(verdict => verdict.Kind).ToArray());
        Assert.Equal("first", stored.Verdicts[0].Comment);
    }

    private static async Task<Article> Ingested(IArticleRepository articles, string slug, string title)
    {
        var article = Seed(slug, title);
        Assert.True((await articles.Create(article)).IsOk);
        var fresh = (await articles.FindById(article.Id)).Value!;
        Assert.True(fresh.AddRevision(
            new NewRevision(
                "rev-1",
                Body,
                "run-1",
                null,
                ["tag"],
                [],
                [],
                [],
                [],
                "2026-01-01T00:00:00.000Z",
                "docs-pipeline"),
            Pipeline).IsOk);
        Assert.True((await articles.Update(fresh)).IsOk);
        return (await articles.FindById(article.Id)).Value!;
    }

    private static void Drive(Article article)
    {
        Assert.True(article.Transition("rev-1", ArticleStatus.Approved, Pipeline).IsOk);
        Assert.True(article.Transition("rev-1", ArticleStatus.Published, Pipeline).IsOk);
    }

    /// <summary>Everything a patch is allowed to move, flattened for comparison.</summary>
    private static string Shape(Article article) =>
        string.Join(
            "|",
            [
                article.PublishedRevisionId ?? "-",
                .. article.Revisions().Select(revision =>
                    $"{revision.Id}:{revision.Status}:{revision.Version ?? "-"}:{revision.Body.Length}"),
                .. article.Audit().Select(entry => $"{entry.RevisionId}:{entry.ToStatus}"),
            ]);

    private static readonly Actor Pipeline = new("docs-pipeline", "Docs pipeline", [Role.Admin]);

    /// <summary>The same for both articles, so the two shapes are comparable.</summary>
    private const string Body = "# Body";

    private static Article Seed(string slug, string title) =>
        new(Guid.NewGuid().ToString(), slug, "incident-reporting", title);

    private static ArticleFeedback Feedback(string id, string at) =>
        ArticleFeedback.New(id, "alpha-slug", "a1", "r1", "too long", "u1", "Rhea", at);

    private static ArticleRequest Request(string id, string at) =>
        ArticleRequest.New(id, "filing", "How do I file?", "nights", "u1", "Rhea", at);

    private static InboxNotification Notice(string id, string uid, string at) =>
        InboxNotification.New(id, uid, NotificationKind.ReleasePublished, "a1", "alpha-slug", "Reporting", "Published", at);

    private static InboxNotification Inbox(string id, string at) =>
        InboxNotification.New(id, "u1", NotificationKind.ReleasePublished, "a1", "alpha-slug", "Reporting", "Published", at);

    private static HelpfulnessVote Vote(string id, string at) =>
        new(id, "alpha-slug", "a1", "r1", false, UnhelpfulReason.Confusing, "u1", "Rhea", at);

    private static PrintAudit Print(string id, string at) =>
        new(id, "a1", "r1", DistributionKind.Print, "u1", "Rhea", at);
}
