using System.Globalization;
using Kebab.Domain;

namespace Kebab.Domain.Tests;

public sealed class ArticleLifecycleTests
{
    private const string Revision = "rev-1";

    private static string BodyWithSteps(int count)
    {
        var body = "# Reporting an Incident\n";
        for (var step = 1; step <= count; step++)
        {
            body += $"\n### Step {step}: Do the thing\n\nInstruction.\n";
        }

        return body;
    }

    private static NewRevision NewRev(string id, string body) =>
        new(
            id,
            body,
            null,
            null,
            [],
            [],
            [],
            [],
            [],
            "2026-06-25T00:00:00Z",
            "author-1");

    private static Actor ActorOf(string uid, Role role) =>
        new(uid, $"{role} {uid}", [role]);

    private static Actor Admin() => ActorOf("admin-1", Role.Admin);

    private static Actor Reviewer() => ActorOf("reviewer-1", Role.Reviewer);

    private static Actor Reader() => ActorOf("reader-1", Role.Reader);

    private static Article ArticleWithRevisionAt(ArticleStatus status)
    {
        var article = new Article("a1", "reporting-an-incident", "incidents", "Incidents");
        var added = article.AddRevision(NewRev(Revision, BodyWithSteps(2)), Admin());
        Assert.True(added.IsOk);
        foreach (var step in RouteTo(status))
        {
            var moved = article.Transition(Revision, step, Admin());
            Assert.True(moved.IsOk, $"legal fixture route {step}");
        }

        return article;
    }

    private static IEnumerable<ArticleStatus> RouteTo(ArticleStatus status) =>
        status switch
        {
            ArticleStatus.InReview => [],
            ArticleStatus.Approved => [ArticleStatus.Approved],
            ArticleStatus.Published => [ArticleStatus.Approved, ArticleStatus.Published],
            ArticleStatus.Rejected => [ArticleStatus.Rejected],
            ArticleStatus.Archived => [ArticleStatus.Archived],
            ArticleStatus.Superseded => [ArticleStatus.Superseded],
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    private static bool IsLegal(ArticleStatus from, ArticleStatus to) =>
        (from, to) switch
        {
            (ArticleStatus.InReview, ArticleStatus.Approved) => true,
            (ArticleStatus.InReview, ArticleStatus.Rejected) => true,
            (ArticleStatus.InReview, ArticleStatus.Archived) => true,
            (ArticleStatus.InReview, ArticleStatus.Superseded) => true,
            (ArticleStatus.Approved, ArticleStatus.Published) => true,
            (ArticleStatus.Approved, ArticleStatus.InReview) => true,
            (ArticleStatus.Approved, ArticleStatus.Archived) => true,
            (ArticleStatus.Approved, ArticleStatus.Superseded) => true,
            (ArticleStatus.Published, ArticleStatus.Archived) => true,
            (ArticleStatus.Rejected, ArticleStatus.InReview) => true,
            (ArticleStatus.Rejected, ArticleStatus.Archived) => true,
            (ArticleStatus.Rejected, ArticleStatus.Superseded) => true,
            _ => false,
        };

    [Fact]
    public void Allows_clios_lifecycle_moves_and_refuses_every_other_pair()
    {
        foreach (var from in ArticleStatuses.All)
        {
            foreach (var to in ArticleStatuses.All)
            {
                var article = ArticleWithRevisionAt(from);
                var outcome = article.Transition(Revision, to, Admin());
                if (IsLegal(from, to))
                {
                    Assert.True(outcome.IsOk, $"{from} -> {to} should succeed");
                    Assert.Equal(from, outcome.Value!.FromStatus);
                    Assert.Equal(to, outcome.Value.ToStatus);
                    Assert.Equal(to, article.Revision(Revision)!.Status);
                }
                else
                {
                    Assert.False(outcome.IsOk, $"{from} -> {to} should fail");
                    Assert.IsType<DomainError.IllegalTransition>(outcome.Error);
                    Assert.Equal(from, article.Revision(Revision)!.Status);
                }
            }
        }
    }

    [Fact]
    public void Reports_a_revision_it_has_never_seen_rather_than_an_illegal_move()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var outcome = article.Transition("rev-unknown", ArticleStatus.Approved, Admin());
        Assert.IsType<DomainError.RevisionNotFound>(outcome.Error);
    }

    [Fact]
    public void Refuses_a_second_revision_carrying_an_id_it_already_holds()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var outcome = article.AddRevision(NewRev(Revision, BodyWithSteps(2)), Admin());
        Assert.IsType<DomainError.DuplicateRevision>(outcome.Error);
        Assert.Single(article.Revisions());
    }

    [Fact]
    public void Records_one_entry_per_decision_in_the_order_they_were_taken()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        foreach (var to in new[] { ArticleStatus.Approved, ArticleStatus.Published, ArticleStatus.Archived })
        {
            Assert.True(article.Transition(Revision, to, Admin()).IsOk);
        }

        var trail = article.Audit().Select(entry => (entry.FromStatus, entry.ToStatus)).ToList();
        Assert.Equal(
            [
                ((ArticleStatus?)null, ArticleStatus.InReview),
                (ArticleStatus.InReview, ArticleStatus.Approved),
                (ArticleStatus.Approved, ArticleStatus.Published),
                (ArticleStatus.Published, ArticleStatus.Archived),
            ],
            trail);
    }

    [Fact]
    public void Names_each_decision_the_way_a_reader_of_the_trail_expects()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        Assert.True(article.Transition(Revision, ArticleStatus.Rejected, Admin()).IsOk);
        Assert.True(article.Transition(Revision, ArticleStatus.InReview, Admin()).IsOk);
        Assert.True(article.Transition(Revision, ArticleStatus.Superseded, Admin()).IsOk);

        var labels = article.Audit().Select(entry => entry.Event.Label()).ToList();
        Assert.Equal(
            [
                "Submitted For Review",
                "Rejected",
                "Submitted For Review",
                "Superseded",
            ],
            labels);
    }

    [Fact]
    public void Stamps_every_entry_with_an_invariant_iso8601_utc_timestamp_in_any_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
        try
        {
            var article = ArticleWithRevisionAt(ArticleStatus.InReview);
            Assert.True(article.Transition(Revision, ArticleStatus.Approved, Admin()).IsOk);
            foreach (var entry in article.Audit())
            {
                Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", entry.CreatedAt);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Accepts_an_injected_timestamp_for_every_entry_creating_path()
    {
        const string At = "2026-06-25T12:34:56.789Z";
        var article = new Article("a1", "reporting-an-incident", "incidents", "Incidents");
        Assert.Equal(At, article.AddRevision(NewRev(Revision, BodyWithSteps(2)), Admin(), At).Value!.CreatedAt);
        Assert.Equal(At, article.Transition(Revision, ArticleStatus.Approved, Admin(), At).Value!.CreatedAt);
        var readiness = new MergeReadiness([], [], 1, ["Needs 1 more approval (0/1)."]);
        Assert.Equal(
            At,
            article.OverrideMergeGate(Revision, ArticleStatus.Published, Admin(), readiness, At).Value!.CreatedAt);
    }

    [Fact]
    public void Attributes_every_entry_to_who_acted_and_when()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var entry = article.Transition(Revision, ArticleStatus.Approved, Admin()).Value!;
        Assert.Equal(Revision, entry.RevisionId);
        Assert.Equal(Admin().Uid, entry.CreatedBy);
        Assert.Equal(Admin().Name, entry.CreatedByName);
        Assert.EndsWith("Z", entry.CreatedAt);
        Assert.Contains("T", entry.CreatedAt, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_earlier_entries_and_revisions_exactly_as_they_were_recorded()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var before = article.Audit().ToList();
        var revisionCount = article.Revisions().Count;
        Assert.True(article.Transition(Revision, ArticleStatus.Archived, Admin()).IsOk);
        Assert.Equal(before, article.Audit().Take(before.Count).ToList());
        Assert.Equal(before.Count + 1, article.Audit().Count);
        Assert.Equal(revisionCount, article.Revisions().Count);
    }

    [Fact]
    public void Names_the_revision_a_reader_sees_once_it_is_published()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Approved);
        Assert.Null(article.PublishedRevisionId);
        Assert.True(article.Transition(Revision, ArticleStatus.Published, Admin()).IsOk);
        Assert.Equal(Revision, article.PublishedRevisionId);
        Assert.Equal(Revision, article.PublishedRevision()!.Id);
    }

    [Fact]
    public void Leaves_readers_with_nothing_once_the_live_revision_is_archived()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Published);
        Assert.True(article.Transition(Revision, ArticleStatus.Archived, Admin()).IsOk);
        Assert.Null(article.PublishedRevisionId);
        Assert.Null(article.PublishedRevision());
    }

    [Fact]
    public void Keeps_the_live_revision_when_a_different_one_is_archived()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Published);
        Assert.True(article.AddRevision(NewRev("rev-2", BodyWithSteps(2)), Admin()).IsOk);
        Assert.True(article.Transition("rev-2", ArticleStatus.Archived, Admin()).IsOk);
        Assert.Equal(Revision, article.PublishedRevisionId);
    }

    [Fact]
    public void Releases_the_first_published_revision_as_one_point_zero()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Approved);
        Assert.True(article.Transition(Revision, ArticleStatus.Published, Admin()).IsOk);
        Assert.Equal("1.0", article.Revision(Revision)!.Version);
    }

    [Fact]
    public void Bumps_only_the_minor_version_for_a_prose_only_rewrite()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Approved);
        Assert.True(article.Transition(Revision, ArticleStatus.Published, Admin()).IsOk);
        var reworded = BodyWithSteps(2) + "\nA clearer closing note.\n";
        Assert.Equal("1.1", PublishNext(article, "rev-2", reworded));
    }

    [Fact]
    public void Bumps_the_major_version_and_resets_the_minor_when_a_step_is_added()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Approved);
        Assert.True(article.Transition(Revision, ArticleStatus.Published, Admin()).IsOk);
        Assert.Equal("2.0", PublishNext(article, "rev-2", BodyWithSteps(3)));
    }

    [Fact]
    public void Bumps_the_major_version_when_a_step_is_removed()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Approved);
        Assert.True(article.Transition(Revision, ArticleStatus.Published, Admin()).IsOk);
        PublishNext(article, "rev-2", BodyWithSteps(3));
        Assert.Equal("3.0", PublishNext(article, "rev-3", BodyWithSteps(2)));
    }

    [Fact]
    public void Keeps_the_version_a_published_revision_was_released_as_after_it_is_archived()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.Published);
        Assert.True(article.Transition(Revision, ArticleStatus.Archived, Admin()).IsOk);
        Assert.Equal("1.0", article.Revision(Revision)!.Version);
    }

    [Fact]
    public void Shows_a_published_head_as_merged() =>
        Assert.Equal(ReviewState.Merged, StateFor(ArticleStatus.Published));

    [Theory]
    [InlineData(ArticleStatus.Rejected)]
    [InlineData(ArticleStatus.Archived)]
    [InlineData(ArticleStatus.Superseded)]
    public void Shows_a_rejected_archived_or_superseded_head_as_closed(ArticleStatus head) =>
        Assert.Equal(ReviewState.Closed, StateFor(head));

    [Fact]
    public void Shows_an_approved_head_as_ready_to_publish() =>
        Assert.Equal(ReviewState.Approved, StateFor(ArticleStatus.Approved));

    [Fact]
    public void Shows_an_in_review_head_with_no_blocking_verdict_as_open() =>
        Assert.Equal(ReviewState.Open, StateFor(ArticleStatus.InReview));

    [Fact]
    public void Shows_an_in_review_head_as_changes_requested_when_a_reviewer_blocks_it()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var review = ReviewOf(Revision, [VerdictOf(VerdictType.RequestChanges, Revision)]);
        Assert.Equal(ReviewState.ChangesRequested, Reviews.DeriveState(review, article));
    }

    [Fact]
    public void Treats_a_blocking_verdict_on_a_superseded_commit_as_stale()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        Assert.True(article.Transition(Revision, ArticleStatus.Superseded, Admin()).IsOk);
        Assert.True(article.AddRevision(NewRev("rev-2", BodyWithSteps(2)), Admin()).IsOk);
        var review = ReviewOf(Revision, [VerdictOf(VerdictType.RequestChanges, Revision)]);
        review.AddCommit("rev-2");
        Assert.Equal(ReviewState.Open, Reviews.DeriveState(review, article));
    }

    [Fact]
    public void Ignores_a_comment_that_asks_for_nothing()
    {
        var article = ArticleWithRevisionAt(ArticleStatus.InReview);
        var review = ReviewOf(Revision, [VerdictOf(VerdictType.Comment, Revision)]);
        Assert.Equal(ReviewState.Open, Reviews.DeriveState(review, article));
    }

    [Fact]
    public void Refuses_a_reader_every_decision()
    {
        foreach (var (from, to) in Decisions)
        {
            var outcome = ArticleWithRevisionAt(from).Transition(Revision, to, Reader());
            Assert.IsType<DomainError.NotPermitted>(outcome.Error);
        }
    }

    [Fact]
    public void Lets_a_reviewer_approve_and_reject_but_not_publish_or_archive()
    {
        Assert.True(ArticleWithRevisionAt(ArticleStatus.InReview).Transition(Revision, ArticleStatus.Approved, Reviewer()).IsOk);
        Assert.True(ArticleWithRevisionAt(ArticleStatus.InReview).Transition(Revision, ArticleStatus.Rejected, Reviewer()).IsOk);
        Assert.IsType<DomainError.NotPermitted>(
            ArticleWithRevisionAt(ArticleStatus.Approved).Transition(Revision, ArticleStatus.Published, Reviewer()).Error);
        Assert.IsType<DomainError.NotPermitted>(
            ArticleWithRevisionAt(ArticleStatus.InReview).Transition(Revision, ArticleStatus.Archived, Reviewer()).Error);
    }

    [Fact]
    public void Lets_an_admin_take_every_decision()
    {
        foreach (var (from, to) in Decisions)
        {
            Assert.True(ArticleWithRevisionAt(from).Transition(Revision, to, Admin()).IsOk);
        }
    }

    [Fact]
    public void Lets_every_role_read_published_articles()
    {
        foreach (var role in new[] { Role.Reader, Role.Reviewer, Role.Admin, Role.Root })
        {
            Assert.True(new Session("uid-1", null, [role]).HasKbAccess());
        }
    }

    [Fact]
    public void Refuses_kb_access_to_a_session_with_no_roles() =>
        Assert.False(new Session("uid-1", null, []).HasKbAccess());

    [Fact]
    public void Root_may_control_the_site_and_still_has_kb_access()
    {
        var root = new Session("uid-0", "Root", [Role.Root]);
        Assert.True(root.HasKbAccess());
        Assert.True(root.MayControl());
        Assert.False(root.MayReview());
    }

    [Fact]
    public void Redacts_feedback_in_place_without_deleting_the_row()
    {
        var feedback = ArticleFeedback.New(
            "fb-1",
            "reporting-an-incident",
            "a1",
            Revision,
            "please clarify step 2",
            "reader-1",
            "Rhea",
            "2026-06-25T00:00:00Z");
        feedback.Redact("2026-06-26T00:00:00Z");
        Assert.Equal(string.Empty, feedback.Message);
        Assert.Equal("2026-06-26T00:00:00Z", feedback.RedactedAt);
        Assert.Equal("reader-1", feedback.Uid);
        Assert.False(feedback.IsReadable());
    }

    [Fact]
    public void Redacts_an_article_request_in_place_without_deleting_the_row()
    {
        var request = ArticleRequest.New(
            "req-1",
            "Night shift filing",
            "How do I file after hours?",
            "The lobby is closed.",
            "reader-1",
            null,
            "2026-06-25T00:00:00Z");
        request.Redact("2026-06-26T00:00:00Z");
        Assert.Equal(string.Empty, request.Topic);
        Assert.Equal(string.Empty, request.Query);
        Assert.Null(request.Context);
        Assert.Equal("2026-06-26T00:00:00Z", request.RedactedAt);
        Assert.Equal("reader-1", request.Uid);
        Assert.False(request.IsReadable());
    }

    private static readonly (ArticleStatus From, ArticleStatus To)[] Decisions =
    [
        (ArticleStatus.InReview, ArticleStatus.Approved),
        (ArticleStatus.InReview, ArticleStatus.Rejected),
        (ArticleStatus.Approved, ArticleStatus.Published),
        (ArticleStatus.InReview, ArticleStatus.Archived),
    ];

    private static string PublishNext(Article article, string id, string body)
    {
        Assert.True(article.AddRevision(NewRev(id, body), Admin()).IsOk);
        Assert.True(article.Transition(id, ArticleStatus.Approved, Admin()).IsOk);
        Assert.True(article.Transition(id, ArticleStatus.Published, Admin()).IsOk);
        return article.Revision(id)!.Version!;
    }

    private static ReviewState StateFor(ArticleStatus head) =>
        Reviews.DeriveState(ReviewOf(Revision, []), ArticleWithRevisionAt(head));

    private static Review ReviewOf(string headRevisionId, IEnumerable<Verdict> verdicts) =>
        Review.Rehydrate(
            "review-1",
            "a1",
            "reporting-an-incident",
            null,
            headRevisionId,
            [headRevisionId],
            [],
            [.. verdicts],
            "2026-06-25T00:00:00Z",
            "author-1");

    private static Verdict VerdictOf(VerdictType kind, string revisionId) =>
        new(kind, Reviewer(), revisionId, "Please tighten step 2.", "2026-06-26T00:00:00Z");
}
