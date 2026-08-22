using Kebab.Application;
using Kebab.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

[ApiController]
public sealed class HumanEndpoints(
    ReaderService reader,
    WorkflowService workflow,
    IArticleRepository articles,
    IReviewRepository reviews,
    IVerificationRepository verifications,
    RecordService records,
    IAssetStore assets,
    IAuthVerifier auth,
    TenantConfig tenant,
    MergePolicy policy) : ControllerBase
{
    [HttpGet("/config.json")]
    public IActionResult Config() => Ok(tenant);

    [HttpGet("/api/me")]
    public async Task<IActionResult> Me()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        return Ok(HumanMaps.Session(session));
    }

    [HttpGet("/api/kb/articles")]
    public async Task<IActionResult> ListArticles()
    {
        var session = await RequireSession(anyRole: true);
        if (session is IActionResult failure)
        {
            return failure;
        }

        var published = await reader.ListPublished();
        var summaries = new List<ArticleSummaryDto>();
        foreach (var article in published)
        {
            var verification = (await verifications.FindBySlug(article.Slug)).Value;
            summaries.Add(HumanMaps.Summary(article, verification));
        }

        return Ok(new ArticleListDto(summaries));
    }

    [HttpGet("/api/kb/articles/{slug}")]
    public async Task<IActionResult> ReadArticle(string slug)
    {
        var session = await RequireSession(anyRole: true);
        if (session is IActionResult failure)
        {
            return failure;
        }

        var found = await reader.ReadPublished(slug);
        if (found is null)
        {
            return Status(404, "Article not found");
        }

        return Ok(HumanMaps.Published(
            found.Value.Article,
            found.Value.Verification,
            await BylineFor(found.Value.Article)));
    }

    [HttpGet("/api/reviews")]
    public async Task<IActionResult> ReviewQueue()
    {
        var session = await RequireReviewer();
        if (session is IActionResult failure)
        {
            return failure;
        }

        var inReview = (await articles.FindByRevisionStatus(ArticleStatus.InReview)).Value ?? [];
        var approved = (await articles.FindByRevisionStatus(ArticleStatus.Approved)).Value ?? [];
        var published = (await articles.FindPublished()).Value ?? [];
        var stale = new List<ReviewQueueItemDto>();
        foreach (var article in published)
        {
            var verification = (await verifications.FindBySlug(article.Slug)).Value;
            if (verification?.Outcome == VerificationOutcome.Failed)
            {
                stale.Add(HumanMaps.QueueItem(article, ArticleStatus.Published));
            }
        }

        return Ok(new ReviewQueueDto(
            inReview.Select(article => HumanMaps.QueueItem(article, ArticleStatus.InReview)).ToList(),
            approved.Select(article => HumanMaps.QueueItem(article, ArticleStatus.Approved)).ToList(),
            stale));
    }

    [HttpGet("/api/reviews/{articleId}")]
    public async Task<IActionResult> ReviewDetail(string articleId)
    {
        var session = await RequireReviewer();
        if (session is IActionResult failure)
        {
            return failure;
        }

        var article = (await articles.FindById(articleId)).Value;
        if (article is null)
        {
            return Status(404, "Article not found");
        }

        var review = (await reviews.FindByArticleId(articleId)).Value;
        var head = review is null ? null : article.Revision(review.HeadRevisionId);
        return Ok(new ReviewDetailDto(
            new { article.Id, article.Slug, article.Title, article.Category },
            article.PublishedRevision()?.Body,
            head?.Body,
            HumanMaps.Review(review, article, policy),
            HumanMaps.Audit(article),
            HumanMaps.Versions(article)));
    }

    [HttpPut("/api/reviews/{articleId}/assignees")]
    public async Task<IActionResult> Assign(string articleId, [FromBody] AssigneesBody body)
    {
        var session = await RequireReviewer();
        if (session is not Session actor)
        {
            return (IActionResult)session;
        }

        var assigned = await workflow.Assign(articleId, body.Uids, actor);
        return assigned.IsOk ? Ok(new { assignees = assigned.Value!.Assignees }) : MapDomain(assigned.Error!);
    }

    [HttpPost("/api/reviews/{articleId}/verdicts")]
    public async Task<IActionResult> Verdict(string articleId, [FromBody] VerdictBody body)
    {
        var session = await RequireReviewer();
        if (session is not Session actor)
        {
            return (IActionResult)session;
        }

        var kind = body.Kind switch
        {
            "Approve" => VerdictType.Approve,
            "RequestChanges" or "Request Changes" => VerdictType.RequestChanges,
            _ => VerdictType.Comment,
        };
        var recorded = await workflow.RecordVerdict(articleId, kind, body.Comment, actor);
        return recorded.IsOk ? Ok(new { recorded = true }) : MapDomain(recorded.Error!);
    }

    [HttpPost("/api/articles/{articleId}/approve")]
    public Task<IActionResult> Approve(string articleId, [FromBody] RevisionBody body) =>
        Drive(articleId, body.RevisionId, ArticleStatus.Approved, reviewer: true);

    [HttpPost("/api/articles/{articleId}/reject")]
    public async Task<IActionResult> Reject(string articleId)
    {
        if (await RequireReviewer() is IActionResult failure)
        {
            return failure;
        }

        var article = (await articles.FindById(articleId)).Value;
        var review = article is null ? null : (await reviews.FindOpenByArticle(article.Id, article)).Value;
        if (article is null || review is null)
        {
            return Status(404, "Article not found");
        }

        return await Drive(articleId, review.HeadRevisionId, ArticleStatus.Rejected, reviewer: true);
    }

    [HttpPost("/api/articles/{articleId}/resubmit")]
    public async Task<IActionResult> Resubmit(string articleId)
    {
        if (await RequireReviewer() is IActionResult failure)
        {
            return failure;
        }

        var article = (await articles.FindById(articleId)).Value;
        var review = article is null ? null : (await reviews.FindByArticleId(articleId)).Value;
        if (article is null || review is null)
        {
            return Status(404, "Article not found");
        }

        return await Drive(articleId, review.HeadRevisionId, ArticleStatus.InReview, reviewer: true);
    }

    [HttpPost("/api/articles/{articleId}/publish")]
    public async Task<IActionResult> Publish(string articleId)
    {
        if (await RequireAdmin() is IActionResult failure)
        {
            return failure;
        }

        var article = (await articles.FindById(articleId)).Value;
        var review = article is null ? null : (await reviews.FindByArticleId(articleId)).Value;
        if (article is null || review is null)
        {
            return Status(404, "Article not found");
        }

        return await Drive(articleId, review.HeadRevisionId, ArticleStatus.Published, reviewer: false, overrideGate: true);
    }

    [HttpPost("/api/articles/{articleId}/archive")]
    public async Task<IActionResult> Archive(string articleId)
    {
        if (await RequireAdmin() is IActionResult failure)
        {
            return failure;
        }

        var article = (await articles.FindById(articleId)).Value;
        if (article?.PublishedRevision() is { } live)
        {
            return await Drive(articleId, live.Id, ArticleStatus.Archived, reviewer: false);
        }

        var review = article is null ? null : (await reviews.FindByArticleId(articleId)).Value;
        if (article is null || review is null)
        {
            return Status(404, "Article not found");
        }

        return await Drive(articleId, review.HeadRevisionId, ArticleStatus.Archived, reviewer: false);
    }

    [HttpPost("/api/me/bookmarks/{slug}")]
    public async Task<IActionResult> Bookmark(string slug)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var bookmark = Domain.Bookmark.Save(session.Uid, slug, RecordService.Now());
        await records.Bookmarks.Save(bookmark);
        return Ok(new { saved = true });
    }

    [HttpDelete("/api/me/bookmarks/{slug}")]
    public async Task<IActionResult> Unbookmark(string slug)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var found = (await records.Bookmarks.Find(session.Uid, slug)).Value;
        if (found is not null)
        {
            found.Redact(RecordService.Now());
            await records.Bookmarks.Save(found);
        }

        return Ok(new { saved = false });
    }

    [HttpPost("/api/me/subscriptions/{category}")]
    public async Task<IActionResult> Subscribe(string category)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        await records.Subscriptions.Save(CategorySubscription.Follow(session.Uid, category, RecordService.Now()));
        return Ok(new { followed = true });
    }

    [HttpPost("/api/kb/articles/{slug}/feedback")]
    public async Task<IActionResult> Feedback(string slug, [FromBody] FeedbackBody body)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return Status(404, "Article not found");
        }

        await records.Feedback.Save(new ArticleFeedback
        {
            Id = Guid.NewGuid().ToString(),
            Slug = slug,
            ArticleId = article.Id,
            RevisionId = article.PublishedRevision()!.Id,
            Message = body.Message,
            Uid = session.Uid,
            Name = session.Name,
            CreatedAt = RecordService.Now(),
        });
        return Ok(new { recorded = true });
    }

    [HttpPost("/api/kb/requests")]
    public async Task<IActionResult> RequestArticle([FromBody] RequestBody body)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        await records.Requests.Save(new ArticleRequest
        {
            Id = Guid.NewGuid().ToString(),
            Topic = body.Topic.Trim().ToLowerInvariant(),
            Query = body.Query,
            Context = body.Context,
            Uid = session.Uid,
            Name = session.Name,
            CreatedAt = RecordService.Now(),
        });
        return Ok(new { recorded = true });
    }

    [HttpGet("/api/me/inbox")]
    public async Task<IActionResult> Inbox()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        return Ok(((await records.Inbox.ListInbox(session.Uid)).Value ?? []).Select(HumanMaps.Inbox));
    }

    [HttpPost("/api/me/inbox/{id}/read")]
    public async Task<IActionResult> MarkInboxRead(string id)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var item = (await records.Inbox.FindById(id)).Value;
        if (item is null || item.RecipientUid != session.Uid)
        {
            return Status(404, "Notification not found");
        }

        item.MarkRead(RecordService.Now());
        await records.Inbox.Save(item);
        return Ok(HumanMaps.Inbox(item));
    }

    [HttpGet("/api/me/bookmarks")]
    public async Task<IActionResult> ListBookmarks()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        return Ok(((await records.Bookmarks.ListSaved(session.Uid)).Value ?? [])
            .Select(bookmark => new BookmarkDto(bookmark.Slug))
            .ToList());
    }

    [HttpGet("/api/me/subscriptions")]
    public async Task<IActionResult> ListSubscriptions()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        return Ok(((await records.Subscriptions.ListFollowed(session.Uid)).Value ?? [])
            .Select(subscription => new SubscriptionDto(subscription.Category))
            .ToList());
    }

    [HttpDelete("/api/me/subscriptions/{category}")]
    public async Task<IActionResult> Unsubscribe(string category)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var found = (await records.Subscriptions.Find(session.Uid, category)).Value;
        if (found is not null)
        {
            found.Redact(RecordService.Now());
            await records.Subscriptions.Save(found);
        }

        return Ok(new { followed = false });
    }

    [HttpGet("/api/me/profile")]
    public async Task<IActionResult> Profile()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var profile = (await records.Profiles.FindByUid(session.Uid)).Value
            ?? UserProfile.New(session.Uid, session.Name ?? session.Uid);
        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    [HttpPut("/api/me/profile")]
    public async Task<IActionResult> SaveProfile([FromBody] ProfileBody body)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var profile = (await records.Profiles.FindByUid(session.Uid)).Value
            ?? UserProfile.New(session.Uid, body.DisplayName);
        profile.DisplayName = body.DisplayName;
        profile.Title = body.Title;
        profile.Credentials = body.Credentials;
        profile.Bio = body.Bio;
        profile.DisplayConsent = body.DisplayConsent;
        await records.Profiles.Save(profile);
        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    [HttpPost("/api/me/profile/photo")]
    public async Task<IActionResult> SavePhoto()
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var file = Request.Form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
        {
            return Status(400, "Photo is required");
        }

        if (file.Length > 2 * 1024 * 1024)
        {
            return Status(413, "Photo is too large");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
        {
            return Status(400, "Photo must be png, jpeg, or webp");
        }

        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var key = $"profiles/{session.Uid}/photo{extension}";
        var stored = await assets.Put(key, buffer.ToArray(), file.ContentType ?? "application/octet-stream");
        if (!stored.IsOk)
        {
            return Status(400, stored.Error!.Message);
        }

        var profile = (await records.Profiles.FindByUid(session.Uid)).Value
            ?? UserProfile.New(session.Uid, session.Name ?? session.Uid);
        profile.PhotoKey = key;
        await records.Profiles.Save(profile);
        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    [HttpGet("/api/admin/feedback")]
    public async Task<IActionResult> ListFeedback()
    {
        var session = await RequireAdmin();
        if (session is IActionResult failure)
        {
            return failure;
        }

        return Ok(((await records.Feedback.ListForTriage()).Value ?? []).Select(HumanMaps.Feedback));
    }

    [HttpGet("/api/admin/article-requests")]
    public async Task<IActionResult> ListRequests()
    {
        var session = await RequireAdmin();
        if (session is IActionResult failure)
        {
            return failure;
        }

        return Ok(((await records.Requests.ListForTriage()).Value ?? []).Select(HumanMaps.Request));
    }

    [HttpPost("/api/admin/article-requests/{id}/resolve")]
    public async Task<IActionResult> ResolveRequest(string id, [FromBody] RequestResolveBody body)
    {
        if (await RequireAdmin() is not Session actor)
        {
            return (IActionResult)await RequireAdmin();
        }

        var item = (await records.Requests.FindById(id)).Value;
        if (item is null)
        {
            return Status(404, "Request not found");
        }

        switch (body.Status)
        {
            case "in_progress":
                item.StartTriage(actor.Uid, body.ArticleId ?? item.ArticleId ?? "");
                break;
            case "fulfilled":
                item.TriagedByUid = actor.Uid;
                item.Fulfil();
                break;
            default:
                return Status(400, "Unknown request status");
        }

        await records.Requests.Save(item);
        return Ok(HumanMaps.Request(item));
    }

    [HttpPost("/api/admin/article-requests/{id}/redact")]
    public async Task<IActionResult> RedactRequest(string id)
    {
        if (await RequireAdmin() is IActionResult failure)
        {
            return failure;
        }

        var item = (await records.Requests.FindById(id)).Value;
        if (item is null)
        {
            return Status(404, "Request not found");
        }

        item.Redact(RecordService.Now());
        await records.Requests.Save(item);
        return Ok(HumanMaps.Request(item));
    }

    [HttpPost("/api/admin/feedback/{id}/resolve")]
    public async Task<IActionResult> ResolveFeedback(string id)
    {
        if (await RequireAdmin() is not Session actor)
        {
            return (IActionResult)await RequireAdmin();
        }

        var item = (await records.Feedback.FindById(id)).Value;
        if (item is null)
        {
            return Status(404, "Feedback not found");
        }

        item.Resolve(actor.Uid, RecordService.Now());
        await records.Feedback.Save(item);
        return Ok(HumanMaps.Feedback(item));
    }

    [HttpPost("/api/admin/feedback/{id}/redact")]
    public async Task<IActionResult> RedactFeedback(string id)
    {
        var session = await RequireAdmin();
        if (session is IActionResult failure)
        {
            return failure;
        }

        var item = (await records.Feedback.FindById(id)).Value;
        if (item is null)
        {
            return Status(404, "Feedback not found");
        }

        item.Redact(RecordService.Now());
        await records.Feedback.Save(item);
        return Ok(new { redacted = true });
    }

    [HttpPost("/api/kb/articles/{slug}/helpfulness")]
    public async Task<IActionResult> Helpfulness(string slug, [FromBody] HelpfulnessBody body)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return Status(404, "Article not found");
        }

        await records.Helpfulness.Record(new HelpfulnessVote(
            Guid.NewGuid().ToString(),
            slug,
            article.Id,
            article.PublishedRevision()!.Id,
            body.Helpful,
            body.Reason,
            session.Uid,
            session.Name,
            RecordService.Now()));
        return Ok(new { recorded = true });
    }

    [HttpPost("/api/kb/articles/{slug}/print")]
    public async Task<IActionResult> Print(string slug)
    {
        if (await RequireSession(true) is not Session session)
        {
            return (IActionResult)await RequireSession(true);
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return Status(404, "Article not found");
        }

        await records.Prints.Record(new PrintAudit(
            Guid.NewGuid().ToString(),
            article.Id,
            article.PublishedRevision()!.Id,
            DistributionKind.Print,
            session.Uid,
            session.Name,
            RecordService.Now()));
        return Ok(new { recorded = true });
    }

    private async Task<IActionResult> Drive(
        string articleId,
        string revisionId,
        ArticleStatus to,
        bool reviewer,
        bool overrideGate = false)
    {
        var session = reviewer ? await RequireReviewer() : await RequireAdmin();
        if (session is not Session actor)
        {
            return (IActionResult)session;
        }

        var moved = await workflow.Drive(articleId, revisionId, to, actor, overrideGate);
        return moved.IsOk ? Ok(new { revisionId, to = to.Label() }) : MapDomain(moved.Error!);
    }

    private async Task<BylineDto?> BylineFor(Article article)
    {
        var published = article.Audit().LastOrDefault(entry => entry.Event == ArticleEventType.Published);
        if (published is null)
        {
            return null;
        }

        var profile = (await records.Profiles.FindByUid(published.CreatedBy)).Value;
        if (profile is null || !profile.MayAppearOnByline())
        {
            var fallback = published.CreatedByName ?? published.CreatedBy;
            return new BylineDto(fallback, null, null, Initials(fallback));
        }

        return new BylineDto(
            profile.DisplayName,
            profile.Title,
            PhotoUrl(profile),
            Initials(profile.DisplayName));
    }

    private string? PhotoUrl(UserProfile profile) =>
        profile.PhotoKey is null ? null : assets.UrlFor(profile.PhotoKey);

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "?";
        }

        return parts.Length == 1
            ? parts[0][..1].ToUpperInvariant()
            : string.Concat(parts[0].AsSpan(0, 1), parts[^1].AsSpan(0, 1)).ToUpperInvariant();
    }

    private async Task<object> RequireSession(bool anyRole)
    {
        var verified = await auth.Verify(Request.Headers.Authorization.ToString());
        if (!verified.IsOk)
        {
            return Status(401, verified.Error!.Message);
        }

        if (anyRole && !verified.Value!.HasKbAccess())
        {
            return Status(403, "Forbidden");
        }

        return verified.Value!;
    }

    private async Task<object> RequireReviewer()
    {
        var session = await RequireSession(true);
        if (session is Session actor && actor.MayReview())
        {
            return actor;
        }

        return session is IActionResult result ? result : Status(403, "Forbidden");
    }

    private async Task<object> RequireAdmin()
    {
        var session = await RequireSession(true);
        if (session is Session actor && actor.Roles.Contains(Role.Admin))
        {
            return actor;
        }

        return session is IActionResult result ? result : Status(403, "Forbidden");
    }

    private IActionResult MapDomain(DomainError error) =>
        error switch
        {
            DomainError.RevisionNotFound => Status(404, error.Message),
            DomainError.NotPermitted => Status(403, error.Message),
            DomainError.IllegalTransition => Status(409, error.Message),
            _ => Status(400, error.Message),
        };

    private ObjectResult Status(int status, string error) => StatusCode(status, new ErrorBody(error));
}

public sealed record AssigneesBody(IReadOnlyList<string> Uids);
public sealed record VerdictBody(string Kind, string? Comment);
public sealed record RevisionBody(string RevisionId);
public sealed record FeedbackBody(string Message);
public sealed record RequestBody(string Topic, string Query, string? Context);
public sealed record ProfileBody(string DisplayName, string? Title, string? Credentials, string? Bio, bool DisplayConsent);
public sealed record RequestResolveBody(string Status, string? ArticleId);
public sealed record HelpfulnessBody(bool Helpful, UnhelpfulReason? Reason);
