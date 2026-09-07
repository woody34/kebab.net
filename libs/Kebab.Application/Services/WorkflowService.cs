using Kebab.Domain;

namespace Kebab.Application;

/// <summary>
/// Failures a workflow action can surface. Domain rule breaches keep their
/// vocabulary; a storage fault is a distinct backend path so transport can map
/// it to a server error instead of blaming the request.
/// </summary>
public abstract record WorkflowError(string Message)
{
    public sealed record ArticleNotFound(string ArticleId) : WorkflowError("Article not found");

    public sealed record ReviewNotFound(string ArticleId) : WorkflowError("Review not found");

    public sealed record Domain(DomainError Inner) : WorkflowError(Inner.Message);

    public sealed record Backend(PortError Inner) : WorkflowError(Inner.Message);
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

    public async Task<Result<AuditEntry, WorkflowError>> Drive(
        string articleId,
        string revisionId,
        ArticleStatus to,
        Session session,
        bool overrideGate = false)
    {
        var resolved = await ResolveArticle(articleId);
        if (!resolved.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(resolved.Error!);
        }

        var article = resolved.Value!;
        var open = await reviews.FindOpenByArticle(article);
        if (!open.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Backend(open.Error!));
        }

        return await DriveResolved(article, open.Value, revisionId, to, session, overrideGate);
    }

    /// <summary>Rejects the head of the open review.</summary>
    public async Task<Result<AuditEntry, WorkflowError>> Reject(string articleId, Session session) =>
        await DriveOpenHead(articleId, ArticleStatus.Rejected, session, overrideGate: false);

    /// <summary>
    /// Returns the head of the open review to In Review. Only an open review
    /// (head In Review or Approved) can be resubmitted; a rejected head is
    /// closed and re-enters through a fresh ingest.
    /// </summary>
    public async Task<Result<AuditEntry, WorkflowError>> Resubmit(string articleId, Session session) =>
        await DriveOpenHead(articleId, ArticleStatus.InReview, session, overrideGate: false);

    /// <summary>
    /// Publishes the head of the open review, recording any unmet merge-gate
    /// reasons on the audit entry.
    /// </summary>
    public async Task<Result<AuditEntry, WorkflowError>> Publish(string articleId, Session session) =>
        await DriveOpenHead(articleId, ArticleStatus.Published, session, overrideGate: true);

    /// <summary>
    /// Archives the live revision when one exists; otherwise archives the head
    /// of the latest review — closed reviews included, since archiving is how a
    /// dead-end article is retired.
    /// </summary>
    public async Task<Result<AuditEntry, WorkflowError>> Archive(string articleId, Session session)
    {
        var resolved = await ResolveArticle(articleId);
        if (!resolved.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(resolved.Error!);
        }

        var article = resolved.Value!;
        if (article.PublishedRevision() is { } live)
        {
            return await DriveResolved(article, review: null, live.Id, ArticleStatus.Archived, session, overrideGate: false);
        }

        var latest = await reviews.FindByArticleId(articleId);
        if (!latest.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Backend(latest.Error!));
        }

        if (latest.Value is not { } review)
        {
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.ReviewNotFound(articleId));
        }

        return await DriveResolved(article, review, review.HeadRevisionId, ArticleStatus.Archived, session, overrideGate: false);
    }

    public async Task<Result<Verdict, WorkflowError>> RecordVerdict(
        string articleId,
        VerdictType kind,
        string? comment,
        Session session)
    {
        var resolved = await ResolveOpenReview(articleId);
        if (!resolved.IsOk)
        {
            return Result<Verdict, WorkflowError>.Err(resolved.Error!);
        }

        var (article, review) = resolved.Value!;
        if (!session.MayReview())
        {
            return Result<Verdict, WorkflowError>.Err(new WorkflowError.Domain(
                new DomainError.NotPermitted(session.ToActor().RoleLabels(), review.HeadRevisionId, ArticleStatus.Approved)));
        }

        var verdict = new Verdict(kind, session.ToActor(), review.HeadRevisionId, comment, Clock.Now());
        review.RecordVerdict(verdict);
        var saved = await reviews.Update(review);
        if (!saved.IsOk)
        {
            return Result<Verdict, WorkflowError>.Err(new WorkflowError.Backend(saved.Error!));
        }

        await _events.Announce(EventAnnouncer.Verdict(article, review, verdict));
        return Result<Verdict, WorkflowError>.Ok(verdict);
    }

    public async Task<Result<Review, WorkflowError>> Assign(string articleId, IReadOnlyList<string> uids, Session session)
    {
        if (!session.MayReview())
        {
            return Result<Review, WorkflowError>.Err(new WorkflowError.Domain(
                new DomainError.NotPermitted(session.ToActor().RoleLabels(), articleId, ArticleStatus.Approved)));
        }

        var resolved = await ResolveOpenReview(articleId);
        if (!resolved.IsOk)
        {
            return Result<Review, WorkflowError>.Err(resolved.Error!);
        }

        var review = resolved.Value!.Review;
        review.AssignReviewers(uids);
        var saved = await reviews.Update(review);
        if (!saved.IsOk)
        {
            return Result<Review, WorkflowError>.Err(new WorkflowError.Backend(saved.Error!));
        }

        return Result<Review, WorkflowError>.Ok(review);
    }

    private async Task<Result<AuditEntry, WorkflowError>> DriveOpenHead(
        string articleId,
        ArticleStatus to,
        Session session,
        bool overrideGate)
    {
        var resolved = await ResolveOpenReview(articleId);
        if (!resolved.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(resolved.Error!);
        }

        var (article, review) = resolved.Value!;
        return await DriveResolved(article, review, review.HeadRevisionId, to, session, overrideGate);
    }

    private async Task<Result<AuditEntry, WorkflowError>> DriveResolved(
        Article article,
        Review? review,
        string revisionId,
        ArticleStatus to,
        Session session,
        bool overrideGate)
    {
        var revision = article.Revision(revisionId);
        if (revision is null)
        {
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Domain(
                new DomainError.RevisionNotFound(revisionId)));
        }

        // Publishing is Approved → Published. An admin override still honors that
        // machine: first approve an in-review head, then publish with the unmet
        // merge-gate reasons recorded on the Published audit entry.
        if (to == ArticleStatus.Published && revision.Status == ArticleStatus.InReview)
        {
            if (!session.ToActor().MayDrive(ArticleStatus.Published))
            {
                return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Domain(
                    new DomainError.NotPermitted(session.ToActor().RoleLabels(), revisionId, to)));
            }

            var approved = article.Transition(revisionId, ArticleStatus.Approved, session.ToActor());
            if (!approved.IsOk)
            {
                return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Domain(approved.Error!));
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
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Domain(moved.Error!));
        }

        // A transition moves one revision's status, the published pointer and
        // one or two audit entries. Saving would rewrite every revision body
        // the article has ever carried to record that.
        var saved = await articles.Update(article);
        if (!saved.IsOk)
        {
            return Result<AuditEntry, WorkflowError>.Err(new WorkflowError.Backend(saved.Error!));
        }

        if (to == ArticleStatus.Published)
        {
            await FanOutPublish(article, session);
        }

        await _events.Announce(EventAnnouncer.StatusChanged(EventAnnouncer.TypeFor(to), article, moved.Value!));
        return Result<AuditEntry, WorkflowError>.Ok(moved.Value!);
    }

    /// <summary>
    /// Best-effort fan-out after the publish already committed: a failed inbox
    /// or request write must not roll the reader-visible publish back into an
    /// error, so per-row failures are deliberately tolerated (an unfulfilled
    /// request is retried by the next publish).
    /// </summary>
    private async Task FanOutPublish(Article article, Session session)
    {
        var followers = (await subscriptions.ListFollowers(article.Category)).Value ?? [];
        foreach (var follower in followers)
        {
            _ = await inbox.Save(InboxNotification.New(
                Guid.NewGuid().ToString(),
                follower.Uid,
                NotificationKind.ReleasePublished,
                article.Id,
                article.Slug,
                article.Title,
                $"{article.Title} was published.",
                Clock.Now(),
                actorUid: session.Uid,
                actorName: session.Name));
        }

        foreach (var request in (await requests.ListForArticle(article.Id)).Value ?? [])
        {
            request.Fulfil();
            var saved = await requests.Save(request);
            if (!saved.IsOk)
            {
                continue;
            }

            _ = await inbox.Save(InboxNotification.New(
                Guid.NewGuid().ToString(),
                request.Uid,
                NotificationKind.ArticleRequestFulfilled,
                article.Id,
                article.Slug,
                article.Title,
                $"The article you requested, {article.Title}, is now published.",
                Clock.Now()));
        }
    }

    private async Task<Result<Article, WorkflowError>> ResolveArticle(string articleId)
    {
        var found = await articles.FindById(articleId);
        if (!found.IsOk)
        {
            return Result<Article, WorkflowError>.Err(new WorkflowError.Backend(found.Error!));
        }

        return found.Value is { } article
            ? Result<Article, WorkflowError>.Ok(article)
            : Result<Article, WorkflowError>.Err(new WorkflowError.ArticleNotFound(articleId));
    }

    private async Task<Result<(Article Article, Review Review), WorkflowError>> ResolveOpenReview(string articleId)
    {
        var resolved = await ResolveArticle(articleId);
        if (!resolved.IsOk)
        {
            return Result<(Article, Review), WorkflowError>.Err(resolved.Error!);
        }

        var article = resolved.Value!;
        var open = await reviews.FindOpenByArticle(article);
        if (!open.IsOk)
        {
            return Result<(Article, Review), WorkflowError>.Err(new WorkflowError.Backend(open.Error!));
        }

        return open.Value is { } review
            ? Result<(Article, Review), WorkflowError>.Ok((article, review))
            : Result<(Article, Review), WorkflowError>.Err(new WorkflowError.ReviewNotFound(articleId));
    }
}
