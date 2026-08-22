using System.Text.Json;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Memory;
using Kebab.TestSupport;

namespace Kebab.Application.Tests;

public sealed class EventPublicationTests
{
    [Fact]
    public async Task Ingest_announces_revision_ingested_without_a_separate_submitted_for_review_event()
    {
        // Per the event contract, article.revision-ingested stands for both the
        // new revision and its Submitted For Review audit entry; emitting an
        // article.submitted-for-review alongside it would double-count.
        var events = new MemoryEventPublisher();
        var articles = new InMemoryArticleRepository();
        var reviews = new InMemoryReviewRepository();
        var service = new IngestService(articles, reviews, new InMemoryAssetStore(), events);
        var steps = Capture("evented-article", "run-1", "How to file.");

        var outcome = await service.Ingest(new IngestRequest(steps, new Dictionary<string, byte[]> { ["01-list.png"] = [1] }));
        Assert.True(outcome.IsOk);
        Assert.Contains(events.Published(), item => item.Type == DomainEventTypes.RevisionIngested);
        Assert.DoesNotContain(events.Published(), item => item.Type == DomainEventTypes.SubmittedForReview);
        Assert.All(events.Published(), item => Assert.Equal(DomainEvent.ContractVersion, item.Version));
        Assert.All(events.Published(), item => Assert.Equal(DomainEvent.ArticleAggregate, item.AggregateType));
    }

    [Fact]
    public async Task A_changed_re_ingest_supersedes_the_open_head()
    {
        var events = new MemoryEventPublisher();
        var articles = new InMemoryArticleRepository();
        var service = new IngestService(articles, new InMemoryReviewRepository(), new InMemoryAssetStore(), events);
        await service.Ingest(new IngestRequest(Capture("supersede-me", "run-1", "First."), new Dictionary<string, byte[]> { ["01-list.png"] = [1] }));
        await service.Ingest(new IngestRequest(Capture("supersede-me", "run-2", "Second."), new Dictionary<string, byte[]> { ["01-list.png"] = [2] }));

        Assert.Contains(events.Published(), item => item.Type == DomainEventTypes.Superseded);
        var article = (await articles.FindBySlug("supersede-me")).Value!;
        Assert.Contains(article.Revisions(), revision => revision.Status == ArticleStatus.Superseded);
        Assert.Equal(1, article.Revisions().Count(revision => revision.Status == ArticleStatus.InReview));
    }

    [Fact]
    public async Task Reingesting_an_identical_capture_without_media_is_no_change()
    {
        // Text-only ingests must fingerprint too: an identical screenshot-less
        // recapture settles as noChange instead of superseding its own head.
        var articles = new InMemoryArticleRepository();
        var service = new IngestService(
            articles,
            new InMemoryReviewRepository(),
            new InMemoryAssetStore(),
            new NullEventPublisher());

        var first = await service.Ingest(new IngestRequest(Capture("text-only", "run-1", "How to file."), new Dictionary<string, byte[]>()));
        Assert.True(first.IsOk);
        Assert.True(first.Value!.Created);

        var second = await service.Ingest(new IngestRequest(Capture("text-only", "run-2", "How to file."), new Dictionary<string, byte[]>()));
        Assert.True(second.IsOk);
        Assert.True(second.Value!.NoChange);
        Assert.Equal(first.Value.RevisionId, second.Value.RevisionId);

        var changed = await service.Ingest(new IngestRequest(Capture("text-only", "run-3", "Changed overview."), new Dictionary<string, byte[]>()));
        Assert.True(changed.IsOk);
        Assert.False(changed.Value!.NoChange);
    }

    [Fact]
    public async Task Driving_a_revision_announces_the_status_event()
    {
        var events = new MemoryEventPublisher();
        var articles = new InMemoryArticleRepository();
        var reviews = new InMemoryReviewRepository();
        var ingest = new IngestService(articles, reviews, new InMemoryAssetStore(), events);
        var outcome = await ingest.Ingest(new IngestRequest(
            Capture("workflow-events", "run-1", "How to file."),
            new Dictionary<string, byte[]> { ["01-list.png"] = [1] }));
        var article = (await articles.FindById(outcome.Value!.ArticleId)).Value!;
        var workflow = new WorkflowService(
            articles,
            reviews,
            new InMemoryNotificationRepository(),
            new InMemorySubscriptionRepository(),
            new InMemoryArticleRequestRepository(),
            MergePolicy.ClioDefault,
            events);
        var session = new Session("u2", "Rae", [Role.Reviewer]);

        var moved = await workflow.Drive(article.Id, outcome.Value.RevisionId, ArticleStatus.Approved, session);
        Assert.True(moved.IsOk);
        Assert.Contains(events.Published(), item => item.Type == DomainEventTypes.Approved);
    }

    [Fact]
    public async Task Verification_announces_each_recorded_slug()
    {
        var events = new MemoryEventPublisher();
        var service = new VerificationService(new InMemoryVerificationRepository(), events);
        var recorded = await service.Record(new VerificationReport(
            "run-9",
            [new VerificationResult("evented-article", "failed")]));

        Assert.Equal(1, recorded.Value);
        var published = Assert.Single(events.Published());
        Assert.Equal(DomainEventTypes.VerificationReported, published.Type);
        Assert.Equal("failed", Assert.IsType<VerificationReportedPayload>(published.Payload).Outcome);
    }

    [Fact]
    public async Task Publishing_fans_out_an_inbox_row_to_each_category_follower()
    {
        var events = new MemoryEventPublisher();
        var articles = new InMemoryArticleRepository();
        var reviews = new InMemoryReviewRepository();
        var inbox = new InMemoryNotificationRepository();
        var subscriptions = new InMemorySubscriptionRepository();
        var ingest = new IngestService(articles, reviews, new InMemoryAssetStore(), events);
        var outcome = await ingest.Ingest(new IngestRequest(
            Capture("fanout-article", "run-1", "How to file."),
            new Dictionary<string, byte[]> { ["01-list.png"] = [1] }));
        var article = (await articles.FindById(outcome.Value!.ArticleId)).Value!;
        await subscriptions.Save(CategorySubscription.Follow("u1", article.Category, "2026-01-01T00:00:00.000Z"));
        var workflow = new WorkflowService(
            articles,
            reviews,
            inbox,
            subscriptions,
            new InMemoryArticleRequestRepository(),
            MergePolicy.ClioDefault,
            events);
        var reviewer = new Session("u2", "Rae", [Role.Reviewer]);
        var admin = new Session("u3", "Ada", [Role.Admin]);
        Assert.True((await workflow.Drive(article.Id, outcome.Value.RevisionId, ArticleStatus.Approved, reviewer)).IsOk);
        Assert.True((await workflow.Drive(article.Id, outcome.Value.RevisionId, ArticleStatus.Published, admin, true)).IsOk);

        var delivered = (await inbox.ListInbox("u1")).Value!;
        Assert.Contains(delivered, item => item.Kind == NotificationKind.ReleasePublished && item.Slug == "fanout-article");
    }

    private static ArticleStepsJson Capture(string slug, string runId, string overview) =>
        StepsValidator.Validate(JsonDocument.Parse(CaptureBuilder.Json(slug, runId, overview)).RootElement.Clone());
}
