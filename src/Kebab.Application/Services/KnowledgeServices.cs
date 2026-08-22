using System.Text.Json;
using Kebab.Domain;

namespace Kebab.Application;

public sealed record VerificationReport(string? RunId, IReadOnlyList<VerificationResult> Results);

public sealed record VerificationResult(string Slug, string Outcome);

public sealed class VerificationService(IVerificationRepository verifications, IEventPublisher events)
{
    private readonly EventAnnouncer _events = new(events);

    public async Task<Result<int, PortError>> Record(VerificationReport report)
    {
        var recorded = 0;
        var at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        foreach (var result in report.Results)
        {
            var outcome = VerificationOutcomes.Parse(result.Outcome);
            if (outcome is null)
            {
                continue;
            }

            var entry = new VerificationEntry(result.Slug, outcome.Value, report.RunId, at);
            var saved = await verifications.Record(entry);
            if (!saved.IsOk)
            {
                return Result<int, PortError>.Err(saved.Error!);
            }

            await _events.Announce(EventAnnouncer.Verification(entry));
            recorded++;
        }

        return Result<int, PortError>.Ok(recorded);
    }

    public Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug) => verifications.FindBySlug(slug);
}

public sealed class WorkflowService(
    IArticleRepository articles,
    IReviewRepository reviews,
    INotificationRepository inbox,
    ISubscriptionRepository subscriptions,
    IArticleRequestRepository requests,
    MergePolicy policy,
    IEventPublisher events)
{
    private readonly EventAnnouncer _events = new(events);
    public async Task<Result<AuditEntry, DomainError>> Drive(
        string articleId,
        string revisionId,
        ArticleStatus to,
        Session session,
        bool overrideGate = false)
    {
        var article = await RequireArticle(articleId);
        if (article is null)
        {
            return Result<AuditEntry, DomainError>.Err(new DomainError.RevisionNotFound(revisionId));
        }

        var review = (await reviews.FindOpenByArticle(article.Id, article)).Value;
        var revision = article.Revision(revisionId);
        if (revision is null)
        {
            return Result<AuditEntry, DomainError>.Err(new DomainError.RevisionNotFound(revisionId));
        }

        // Publishing is Approved → Published. An admin override still honors that
        // machine: first approve an in-review head, then publish with the unmet
        // merge-gate reasons recorded on the Published audit entry.
        if (to == ArticleStatus.Published && revision.Status == ArticleStatus.InReview)
        {
            if (!session.ToActor().MayDrive(ArticleStatus.Published))
            {
                return Result<AuditEntry, DomainError>.Err(
                    new DomainError.NotPermitted(session.ToActor().RoleLabels(), revisionId, to));
            }

            var approved = article.Transition(revisionId, ArticleStatus.Approved, session.ToActor());
            if (!approved.IsOk)
            {
                return approved;
            }
        }

        Result<AuditEntry, DomainError> moved;
        if (overrideGate && review is not null)
        {
            var readiness = MergeGate.Derive(review, policy);
            moved = article.OverrideMergeGate(revisionId, to, session.ToActor(), readiness);
        }
        else
        {
            moved = article.Transition(revisionId, to, session.ToActor());
        }

        if (!moved.IsOk)
        {
            return moved;
        }

        var saved = await articles.Save(article);
        if (!saved.IsOk)
        {
            return Result<AuditEntry, DomainError>.Err(
                new DomainError.IllegalTransition(to, to, revisionId));
        }

        if (to == ArticleStatus.Published)
        {
            await FanOutPublish(saved.Value!, session);
        }

        await _events.Announce(EventAnnouncer.StatusChanged(EventAnnouncer.TypeFor(to), saved.Value!, moved.Value!));
        return moved;
    }

    public async Task<Result<Verdict, DomainError>> RecordVerdict(
        string articleId,
        VerdictType kind,
        string? comment,
        Session session)
    {
        var article = await RequireArticle(articleId);
        if (article is null)
        {
            return Result<Verdict, DomainError>.Err(new DomainError.RevisionNotFound(articleId));
        }

        var review = (await reviews.FindOpenByArticle(article.Id, article)).Value;
        if (review is null)
        {
            return Result<Verdict, DomainError>.Err(new DomainError.RevisionNotFound(articleId));
        }

        if (!session.MayReview())
        {
            return Result<Verdict, DomainError>.Err(
                new DomainError.NotPermitted(session.ToActor().RoleLabels(), review.HeadRevisionId, ArticleStatus.Approved));
        }

        var verdict = new Verdict(
            kind,
            session.ToActor(),
            review.HeadRevisionId,
            comment,
            DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
        review.Verdicts.Add(verdict);
        await reviews.Save(review);
        await _events.Announce(EventAnnouncer.Verdict(article, review, verdict));
        return Result<Verdict, DomainError>.Ok(verdict);
    }

    public async Task<Result<Review, DomainError>> Assign(string articleId, IReadOnlyList<string> uids, Session session)
    {
        if (!session.MayReview())
        {
            return Result<Review, DomainError>.Err(
                new DomainError.NotPermitted(session.ToActor().RoleLabels(), articleId, ArticleStatus.Approved));
        }

        var article = await RequireArticle(articleId);
        if (article is null)
        {
            return Result<Review, DomainError>.Err(new DomainError.RevisionNotFound(articleId));
        }

        var review = (await reviews.FindOpenByArticle(article.Id, article)).Value;
        if (review is null)
        {
            return Result<Review, DomainError>.Err(new DomainError.RevisionNotFound(articleId));
        }

        review.AssignReviewers(uids);
        await reviews.Save(review);
        return Result<Review, DomainError>.Ok(review);
    }

    private async Task FanOutPublish(Article article, Session session)
    {
        var followers = (await subscriptions.ListFollowers(article.Category)).Value ?? [];
        foreach (var follower in followers)
        {
            await inbox.Save(new InboxNotification
            {
                Id = Guid.NewGuid().ToString(),
                RecipientUid = follower.Uid,
                Kind = NotificationKind.ReleasePublished,
                ArticleId = article.Id,
                Slug = article.Slug,
                ArticleTitle = article.Title,
                Summary = $"{article.Title} was published.",
                CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                ActorUid = session.Uid,
                ActorName = session.Name,
            });
        }

        foreach (var request in (await requests.ListForArticle(article.Id)).Value ?? [])
        {
            request.Fulfil();
            await requests.Save(request);
            await inbox.Save(new InboxNotification
            {
                Id = Guid.NewGuid().ToString(),
                RecipientUid = request.Uid,
                Kind = NotificationKind.ArticleRequestFulfilled,
                ArticleId = article.Id,
                Slug = article.Slug,
                ArticleTitle = article.Title,
                Summary = $"The article you requested, {article.Title}, is now published.",
                CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            });
        }
    }

    private async Task<Article?> RequireArticle(string articleId)
    {
        var found = await articles.FindById(articleId);
        return found.IsOk ? found.Value : null;
    }
}

public sealed class ReaderService(
    IArticleRepository articles,
    IVerificationRepository verifications)
{
    public async Task<IReadOnlyList<Article>> ListPublished() =>
        (await articles.FindPublished()).Value ?? [];

    public async Task<(Article Article, VerificationEntry? Verification)?> ReadPublished(string slug)
    {
        var article = (await articles.FindBySlug(slug)).Value;
        if (article?.PublishedRevision() is null)
        {
            return null;
        }

        var verification = (await verifications.FindBySlug(slug)).Value;
        return (article, verification);
    }
}

public sealed class RecordService(
    IBookmarkRepository bookmarks,
    ISubscriptionRepository subscriptions,
    IFeedbackRepository feedback,
    IArticleRequestRepository requests,
    INotificationRepository inbox,
    IProfileRepository profiles,
    IHelpfulnessRepository helpfulness,
    IPrintAuditRepository prints)
{
    public IBookmarkRepository Bookmarks => bookmarks;
    public ISubscriptionRepository Subscriptions => subscriptions;
    public IFeedbackRepository Feedback => feedback;
    public IArticleRequestRepository Requests => requests;
    public INotificationRepository Inbox => inbox;
    public IProfileRepository Profiles => profiles;
    public IHelpfulnessRepository Helpfulness => helpfulness;
    public IPrintAuditRepository Prints => prints;

    public static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
}

public static class VerificationReports
{
    public static Result<VerificationReport, string> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Result<VerificationReport, string>.Err("verification report must be an object");
        }

        string? runId = null;
        if (root.TryGetProperty("runId", out var run))
        {
            if (run.ValueKind == JsonValueKind.Null)
            {
                runId = null;
            }
            else if (run.ValueKind != JsonValueKind.String || (run.GetString()?.Length ?? 0) > 512)
            {
                return Result<VerificationReport, string>.Err("Field \"runId\" must be a string of at most 512 characters");
            }
            else
            {
                runId = run.GetString();
            }
        }

        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return Result<VerificationReport, string>.Err("Field \"results\" must be an array");
        }

        var count = results.GetArrayLength();
        if (count is < 1 or > 500)
        {
            return Result<VerificationReport, string>.Err("Field \"results\" must contain between 1 and 500 entries");
        }

        var parsed = new List<VerificationResult>();
        var index = 0;
        foreach (var entry in results.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}]\" must be an object");
            }

            var slug = entry.TryGetProperty("slug", out var slugValue) ? slugValue.GetString() : null;
            if (string.IsNullOrEmpty(slug) || slug.Length > 512 || !slug.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}].slug\" must be a path-safe string of at most 512 characters");
            }

            var outcome = entry.TryGetProperty("outcome", out var outcomeValue) ? outcomeValue.GetString() : null;
            if (outcome is not ("passed" or "failed" or "skipped"))
            {
                return Result<VerificationReport, string>.Err($"Field \"results[{index}].outcome\" must be one of: passed, failed, skipped");
            }

            parsed.Add(new VerificationResult(slug, outcome));
            index++;
        }

        return Result<VerificationReport, string>.Ok(new VerificationReport(runId, parsed));
    }
}
