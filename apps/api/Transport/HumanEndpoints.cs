using Kebab.Application;
using Kebab.Domain;
using Kebab.Infrastructure.Assets;
using Kebab.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

[ApiController]
public sealed partial class HumanEndpoints(
    ReaderService reader,
    ReviewService reviewSurface,
    WorkflowService workflow,
    RecordService records,
    IAssetStore assets,
    IAuthVerifier auth,
    CookieSessions cookies,
    TenantConfig tenant,
    IAppearanceRepository appearance,
    MergePolicy policy,
    ILogger<HumanEndpoints> logger) : ControllerBase
{
    private enum Access
    {
        AnyRole,
        Reviewer,
        Admin,
        Root,
    }

    [HttpGet("/config.json")]
    public async Task<IActionResult> Config()
    {
        var loaded = await appearance.Load();
        if (!loaded.IsOk)
        {
            LogAppearanceUnavailable(logger, loaded.Error!.Message);
            return Ok(Branding.Resolve(tenant, SiteAppearance.Empty, assets));
        }

        return Ok(Branding.Resolve(tenant, loaded.Value ?? SiteAppearance.Empty, assets));
    }

    /// <summary>
    /// Answers "who is this?", including the answer "nobody". An anonymous
    /// caller gets 200 with a null body rather than 401: the login page probes
    /// this on every visit to decide whether an already-signed-in reader should
    /// be sent onward, and being signed out there is the expected case, not an
    /// error worth logging in the reader's console.
    ///
    /// Only the two not-signed-in outcomes collapse to null. A storage failure
    /// still surfaces as one, so an outage cannot masquerade as a sign-out and
    /// silently turn every reader into a guest.
    /// </summary>
    [HttpGet("/api/me")]
    public async Task<IActionResult> Me()
    {
        var verified = await VerifyPresented();
        if (!verified.IsOk)
        {
            return verified.Error is AuthError.Unavailable
                ? AuthFailure(verified.Error)
                : Anonymous();
        }

        var session = verified.Value!;
        return session.HasKbAccess()
            ? Ok(HumanMaps.Session(session))
            : this.Error(403, "Forbidden");
    }

    /// <summary>
    /// A literal <c>null</c> body with a 200. Written as a JsonResult because
    /// <c>Ok(null)</c> is intercepted by the no-content formatter and would
    /// answer 204 with an empty body, which is not JSON a client can parse.
    /// </summary>
    private static JsonResult Anonymous() => new(value: null);

    [HttpGet("/api/kb/articles")]
    public async Task<IActionResult> ListArticles()
    {
        var (_, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var listed = await reader.ListPublished();
        if (!listed.IsOk)
        {
            return this.StorageFailure(logger, listed.Error!.Message);
        }

        ForbidCaching();
        return Ok(new ArticleListDto(listed.Value!
            .Select(row => HumanMaps.Summary(row.Article, row.Verification))
            .ToList()));
    }

    [HttpGet("/api/kb/articles/{slug}")]
    public async Task<IActionResult> ReadArticle(string slug)
    {
        var (_, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var found = await reader.ReadPublished(slug);
        if (found is null)
        {
            return this.Error(404, "Article not found");
        }

        ForbidCaching();
        return Ok(HumanMaps.Published(
            found.Value.Article,
            found.Value.Verification,
            assets,
            await BylineFor(found.Value.Article)));
    }

    [HttpGet("/api/reviews")]
    public async Task<IActionResult> ReviewQueue()
    {
        var (_, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        var queue = await reviewSurface.Queue();
        if (!queue.IsOk)
        {
            return this.StorageFailure(logger, queue.Error!.Message);
        }

        return Ok(new ReviewQueueDto(
            queue.Value!.InReview
                .Select(row => HumanMaps.QueueItem(row.Article, ArticleStatus.InReview, row.NoteCount, row.StaleReason))
                .ToList(),
            queue.Value.Approved
                .Select(row => HumanMaps.QueueItem(row.Article, ArticleStatus.Approved, row.NoteCount, row.StaleReason))
                .ToList(),
            queue.Value.Stale
                .Select(row => HumanMaps.QueueItem(row.Article, ArticleStatus.Published, row.NoteCount, row.StaleReason))
                .ToList()));
    }

    [HttpGet("/api/reviews/{articleId}")]
    public async Task<IActionResult> ReviewDetail(string articleId)
    {
        var (_, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        var detail = await reviewSurface.Detail(articleId);
        if (!detail.IsOk)
        {
            return this.StorageFailure(logger, detail.Error!.Message);
        }

        if (detail.Value is not { } view)
        {
            return this.Error(404, "Article not found");
        }

        return Ok(new ReviewDetailDto(
            new ArticleRefDto(view.Article.Id, view.Article.Slug, view.Article.Title, view.Article.Category),
            view.Published?.Body,
            view.Head?.Body,
            HumanMaps.Review(view.Review, view.Article, policy),
            HumanMaps.Audit(view.Article),
            HumanMaps.Versions(view.Article),
            view.Head?.Version,
            view.Head?.SourceRunId,
            view.Published?.Version,
            HumanMaps.ImageSizes(assets, view.Published, view.Head)));
    }

    [HttpPut("/api/reviews/{articleId}/assignees")]
    [JsonBody]
    public async Task<IActionResult> Assign(string articleId, [FromBody] AssigneesBody body)
    {
        var (session, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var assigned = await workflow.Assign(articleId, body.Uids, session!);
        return assigned.IsOk
            ? Ok(new { assignees = assigned.Value!.Assignees })
            : this.MapWorkflow(assigned.Error!, logger);
    }

    [HttpPost("/api/reviews/{articleId}/verdicts")]
    [JsonBody]
    public async Task<IActionResult> Verdict(string articleId, [FromBody] VerdictBody body)
    {
        var (session, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var kind = body.Kind switch
        {
            "Approve" => VerdictType.Approve,
            "RequestChanges" or "Request Changes" => VerdictType.RequestChanges,
            "Comment" => (VerdictType?)VerdictType.Comment,
            _ => null,
        };
        if (kind is null)
        {
            return this.Error(400, $"Unknown verdict kind \"{body.Kind}\"");
        }

        var recorded = await workflow.RecordVerdict(articleId, kind.Value, body.Comment, session!);
        return recorded.IsOk ? Ok(new { recorded = true }) : this.MapWorkflow(recorded.Error!, logger);
    }

    [HttpPost("/api/articles/{articleId}/approve")]
    [JsonBody]
    public async Task<IActionResult> Approve(string articleId, [FromBody] RevisionBody body)
    {
        var (session, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        return DriveResponse(await workflow.Drive(articleId, body.RevisionId, ArticleStatus.Approved, session!));
    }

    [HttpPost("/api/articles/{articleId}/reject")]
    public async Task<IActionResult> Reject(string articleId)
    {
        var (session, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        return DriveResponse(await workflow.Reject(articleId, session!));
    }

    [HttpPost("/api/articles/{articleId}/resubmit")]
    public async Task<IActionResult> Resubmit(string articleId)
    {
        var (session, failure) = await Require(Access.Reviewer);
        if (failure is not null)
        {
            return failure;
        }

        return DriveResponse(await workflow.Resubmit(articleId, session!));
    }

    [HttpPost("/api/articles/{articleId}/publish")]
    public async Task<IActionResult> Publish(string articleId)
    {
        var (session, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        return DriveResponse(await workflow.Publish(articleId, session!));
    }

    [HttpPost("/api/articles/{articleId}/archive")]
    public async Task<IActionResult> Archive(string articleId)
    {
        var (session, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        return DriveResponse(await workflow.Archive(articleId, session!));
    }

    [HttpPost("/api/me/bookmarks/{slug}")]
    public async Task<IActionResult> SaveBookmark(string slug)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var bookmark = Bookmark.Place(session!.Uid, slug, Clock.Now());
        var saved = await records.Bookmarks.Save(bookmark);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new { saved = true });
    }

    [HttpDelete("/api/me/bookmarks/{slug}")]
    public async Task<IActionResult> RemoveBookmark(string slug)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var found = (await records.Bookmarks.Find(session!.Uid, slug)).Value;
        if (found is not null)
        {
            found.Redact(Clock.Now());
            var saved = await records.Bookmarks.Save(found);
            if (!saved.IsOk)
            {
                return this.StorageFailure(logger, saved.Error!.Message);
            }
        }

        return Ok(new { saved = false });
    }

    [HttpPost("/api/me/subscriptions/{category}")]
    public async Task<IActionResult> Subscribe(string category)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var saved = await records.Subscriptions.Save(
            CategorySubscription.Follow(session!.Uid, category, Clock.Now()));
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new { followed = true });
    }

    [HttpPost("/api/kb/articles/{slug}/feedback")]
    [JsonBody]
    public async Task<IActionResult> Feedback(string slug, [FromBody] FeedbackBody body)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return this.Error(404, "Article not found");
        }

        var saved = await records.Feedback.Save(ArticleFeedback.New(
            Guid.NewGuid().ToString(),
            slug,
            article.Id,
            article.PublishedRevision()!.Id,
            body.Message,
            session!.Uid,
            session.Name,
            Clock.Now()));
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new { recorded = true });
    }

    [HttpPost("/api/kb/requests")]
    [JsonBody]
    public async Task<IActionResult> RequestArticle([FromBody] RequestBody body)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var saved = await records.Requests.Save(ArticleRequest.New(
            Guid.NewGuid().ToString(),
            body.Topic.Trim().ToLowerInvariant(),
            body.Query,
            body.Context,
            session!.Uid,
            session.Name,
            Clock.Now()));
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new { recorded = true });
    }

    [HttpGet("/api/me/inbox")]
    public async Task<IActionResult> Inbox()
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        return Ok(((await records.Inbox.ListInbox(session!.Uid)).Value ?? []).Select(HumanMaps.Inbox));
    }

    [HttpPost("/api/me/inbox/read-all")]
    public async Task<IActionResult> MarkInboxReadAll()
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var read = await records.Inbox.MarkAllRead(session!.Uid, Clock.Now());
        return read.IsOk
            ? Ok(new { read = read.Value })
            : this.StorageFailure(logger, read.Error!.Message);
    }

    [HttpPost("/api/me/inbox/{id}/read")]
    public async Task<IActionResult> MarkInboxRead(string id)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var item = (await records.Inbox.FindById(id)).Value;
        if (item is null || item.RecipientUid != session!.Uid)
        {
            return this.Error(404, "Notification not found");
        }

        item.MarkRead(Clock.Now());
        var saved = await records.Inbox.Save(item);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Inbox(item));
    }

    [HttpGet("/api/me/bookmarks")]
    public async Task<IActionResult> ListBookmarks()
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        return Ok(((await records.Bookmarks.ListSaved(session!.Uid)).Value ?? [])
            .Select(bookmark => new BookmarkDto(bookmark.Slug))
            .ToList());
    }

    [HttpGet("/api/me/subscriptions")]
    public async Task<IActionResult> ListSubscriptions()
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        return Ok(((await records.Subscriptions.ListFollowed(session!.Uid)).Value ?? [])
            .Select(subscription => new SubscriptionDto(subscription.Category))
            .ToList());
    }

    [HttpDelete("/api/me/subscriptions/{category}")]
    public async Task<IActionResult> Unsubscribe(string category)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var found = (await records.Subscriptions.Find(session!.Uid, category)).Value;
        if (found is not null)
        {
            found.Redact(Clock.Now());
            var saved = await records.Subscriptions.Save(found);
            if (!saved.IsOk)
            {
                return this.StorageFailure(logger, saved.Error!.Message);
            }
        }

        return Ok(new { followed = false });
    }

    [HttpGet("/api/me/profile")]
    public async Task<IActionResult> Profile()
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var profile = (await records.Profiles.FindByUid(session!.Uid)).Value
            ?? UserProfile.New(session.Uid, session.Name ?? session.Uid);
        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    /// <summary>
    /// A merge patch, not a replace: Settings sends the fields the reader
    /// edited and the rest keep what they had. With a whole-record PUT, a form
    /// that had gone stale in another tab silently reverted every other field
    /// to what it happened to be holding.
    /// </summary>
    [HttpPatch("/api/me/profile")]
    [MergePatchBody]
    public async Task<IActionResult> PatchProfile([FromBody] ProfilePatchBody body)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var profile = (await records.Profiles.FindByUid(session!.Uid)).Value
            ?? UserProfile.New(session.Uid, session.Name ?? session.Uid);
        profile.DisplayName = body.DisplayName.Or(profile.DisplayName)!;
        profile.Title = body.Title.Or(profile.Title);
        profile.Credentials = body.Credentials.Or(profile.Credentials);
        profile.Bio = body.Bio.Or(profile.Bio);
        profile.DisplayConsent = body.DisplayConsent.IsSet
            ? body.DisplayConsent.Value ?? profile.DisplayConsent
            : profile.DisplayConsent;
        var saved = await records.Profiles.Save(profile);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    [HttpPost("/api/me/profile/photo")]
    [RequestSizeLimit(HumanLimits.MaxPhotoRequestBytes)]
    public async Task<IActionResult> SavePhoto(CancellationToken cancellation)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var upload = await UploadedImages.Read(Request, this, UploadKind.Photo, cancellation);
        if (upload.Failure is not null)
        {
            return upload.Failure;
        }

        if (!AssetKeys.IsPathSafe(session!.Uid))
        {
            return this.Error(400, "Photo cannot be stored for this account");
        }

        var key = $"profiles/{session.Uid}/photo{upload.Extension}";
        var stored = await assets.Put(key, upload.Bytes!, cancellation);
        if (!stored.IsOk)
        {
            return this.StorageFailure(logger, stored.Error!.Message);
        }

        var profile = (await records.Profiles.FindByUid(session.Uid)).Value
            ?? UserProfile.New(session.Uid, session.Name ?? session.Uid);
        profile.PhotoKey = key;
        var saved = await records.Profiles.Save(profile);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Profile(profile, PhotoUrl(profile)));
    }

    [HttpGet("/api/admin/feedback")]
    public async Task<IActionResult> ListFeedback()
    {
        var (_, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        return Ok(((await records.Feedback.ListForTriage()).Value ?? []).Select(HumanMaps.Feedback));
    }

    [HttpGet("/api/admin/article-requests")]
    public async Task<IActionResult> ListRequests()
    {
        var (_, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        return Ok(((await records.Requests.ListForTriage()).Value ?? []).Select(HumanMaps.Request));
    }

    [HttpPost("/api/admin/article-requests/{id}/resolve")]
    [JsonBody]
    public async Task<IActionResult> ResolveRequest(string id, [FromBody] RequestResolveBody body)
    {
        var (session, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var item = (await records.Requests.FindById(id)).Value;
        if (item is null)
        {
            return this.Error(404, "Request not found");
        }

        switch (body.Status)
        {
            case RequestStatus.InProgress:
                item.StartTriage(session!.Uid, body.ArticleId ?? item.ArticleId ?? "");
                break;
            case RequestStatus.Fulfilled:
                item.Fulfil(session!.Uid);
                break;
            default:
                return this.Error(400, "Unknown request status");
        }

        var saved = await records.Requests.Save(item);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Request(item));
    }

    [HttpPost("/api/admin/article-requests/{id}/redact")]
    public async Task<IActionResult> RedactRequest(string id)
    {
        var (_, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        var item = (await records.Requests.FindById(id)).Value;
        if (item is null)
        {
            return this.Error(404, "Request not found");
        }

        item.Redact(Clock.Now());
        var saved = await records.Requests.Save(item);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Request(item));
    }

    [HttpPost("/api/admin/feedback/{id}/resolve")]
    public async Task<IActionResult> ResolveFeedback(string id)
    {
        var (session, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        var item = (await records.Feedback.FindById(id)).Value;
        if (item is null)
        {
            return this.Error(404, "Feedback not found");
        }

        item.Resolve(session!.Uid, Clock.Now());
        var saved = await records.Feedback.Save(item);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(HumanMaps.Feedback(item));
    }

    [HttpPost("/api/admin/feedback/{id}/redact")]
    public async Task<IActionResult> RedactFeedback(string id)
    {
        var (_, failure) = await Require(Access.Admin);
        if (failure is not null)
        {
            return failure;
        }

        var item = (await records.Feedback.FindById(id)).Value;
        if (item is null)
        {
            return this.Error(404, "Feedback not found");
        }

        item.Redact(Clock.Now());
        var saved = await records.Feedback.Save(item);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new { redacted = true });
    }

    [HttpPost("/api/kb/articles/{slug}/helpfulness")]
    [JsonBody]
    public async Task<IActionResult> Helpfulness(string slug, [FromBody] HelpfulnessBody body)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        if (HumanValidation.FirstOffender(body) is { } offence)
        {
            return this.Error(400, offence);
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return this.Error(404, "Article not found");
        }

        var recorded = await records.Helpfulness.Record(new HelpfulnessVote(
            Guid.NewGuid().ToString(),
            slug,
            article.Id,
            article.PublishedRevision()!.Id,
            body.Helpful,
            body.Reason,
            session!.Uid,
            session.Name,
            Clock.Now()));
        if (!recorded.IsOk)
        {
            return this.StorageFailure(logger, recorded.Error!.Message);
        }

        return Ok(new { recorded = true });
    }

    [HttpPost("/api/kb/articles/{slug}/print")]
    public async Task<IActionResult> Print(string slug)
    {
        var (session, failure) = await Require(Access.AnyRole);
        if (failure is not null)
        {
            return failure;
        }

        var article = (await reader.ReadPublished(slug))?.Article;
        if (article?.PublishedRevision() is null)
        {
            return this.Error(404, "Article not found");
        }

        var recorded = await records.Prints.Record(new PrintAudit(
            Guid.NewGuid().ToString(),
            article.Id,
            article.PublishedRevision()!.Id,
            DistributionKind.Print,
            session!.Uid,
            session.Name,
            Clock.Now()));
        if (!recorded.IsOk)
        {
            return this.StorageFailure(logger, recorded.Error!.Message);
        }

        return Ok(new { recorded = true });
    }

    /// <summary>
    /// Published knowledge-base payloads must not be stored by the browser:
    /// a later publish has to show up the next time a reader opens the list
    /// or the article, not a cached copy of the previous revision.
    /// </summary>
    private void ForbidCaching()
    {
        Response.Headers.CacheControl = "no-store";
    }

    private IActionResult DriveResponse(Result<AuditEntry, WorkflowError> moved) =>
        moved.IsOk
            ? Ok(new { revisionId = moved.Value!.RevisionId, to = moved.Value.ToStatus.Label() })
            : this.MapWorkflow(moved.Error!, logger);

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

    /// <summary>
    /// The single authorization gate: verifies the presented credential once
    /// per request and yields either a session or the failure to return.
    /// A Bearer header (machine tests, JWT IdP) wins over the HttpOnly session
    /// cookie issued at login. Token verification details are logged, never
    /// echoed to the client.
    /// </summary>
    private async Task<(Session? Session, IActionResult? Failure)> Require(Access access)
    {
        var verified = await VerifyPresented();
        if (!verified.IsOk)
        {
            return (null, AuthFailure(verified.Error!));
        }

        var session = verified.Value!;
        if (!session.HasKbAccess())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        if (access == Access.Reviewer && !session.MayReview())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        if (access == Access.Admin && !session.Roles.Contains(Role.Admin) && !session.MayControl())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        if (access == Access.Root && !session.MayControl())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        return (session, null);
    }

    private async Task<Result<Session, AuthError>> VerifyPresented()
    {
        var header = MachineTokens.Presented(Request.Headers.Authorization.ToString());
        if (!string.IsNullOrEmpty(header))
        {
            return await auth.Verify(header);
        }

        if (Request.Cookies.TryGetValue(SessionTickets.CookieName, out var ticket)
            && !string.IsNullOrEmpty(ticket))
        {
            return await cookies.Resolve(ticket);
        }

        return Result<Session, AuthError>.Err(new AuthError.MissingToken());
    }

    private IActionResult AuthFailure(AuthError error) => this.MapAuth(error, logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Appearance overlay unavailable, using tenant defaults: {Detail}")]
    private static partial void LogAppearanceUnavailable(ILogger logger, string detail);
}

public static class HumanLimits
{
    public const long MaxPhotoRequestBytes = 5L * 1024 * 1024;
    public const long MaxPhotoBytes = 2L * 1024 * 1024;
    public const int MaxMessageChars = 10_000;
    public const int MaxFieldChars = 500;

    /// <summary>Generous next to a GUID, which is what every id here is.</summary>
    public const int MaxIdChars = 128;

    /// <summary>The longest address SMTP will carry.</summary>
    public const int MaxEmailChars = 320;

    public const int MaxPasswordChars = 200;

    /// <summary>More reviewers than any one article has ever needed.</summary>
    public const int MaxAssignees = 50;
}

/// <summary>
/// First-offender length checks for human-submitted text, mirroring the steps
/// validator's error shape.
/// </summary>
internal static class HumanValidation
{
    public static string? FirstOffender(FeedbackBody body) =>
        TooLong("message", body.Message, HumanLimits.MaxMessageChars);

    public static string? FirstOffender(RequestBody body) =>
        TooLong("topic", body.Topic, HumanLimits.MaxFieldChars)
        ?? TooLong("query", body.Query, HumanLimits.MaxMessageChars)
        ?? TooLong("context", body.Context, HumanLimits.MaxMessageChars);

    /// <summary>
    /// A patch may clear an optional field by sending null; a display name is
    /// what the byline shows, so clearing that one is refused rather than
    /// quietly ignored.
    /// </summary>
    public static string? FirstOffender(ProfilePatchBody body) =>
        (body.DisplayName.Clears() ? "Field \"displayName\" cannot be cleared" : null)
        ?? TooLong("displayName", body.DisplayName.Value, HumanLimits.MaxFieldChars)
        ?? TooLong("title", body.Title.Value, HumanLimits.MaxFieldChars)
        ?? TooLong("credentials", body.Credentials.Value, HumanLimits.MaxFieldChars)
        ?? TooLong("bio", body.Bio.Value, HumanLimits.MaxMessageChars);

    public static string? FirstOffender(VerdictBody body) =>
        TooLong("comment", body.Comment, HumanLimits.MaxMessageChars);

    public static string? FirstOffender(LoginBody body) =>
        TooLong("email", body.Email, HumanLimits.MaxEmailChars)
        ?? TooLong("password", body.Password, HumanLimits.MaxPasswordChars);

    public static string? FirstOffender(RevisionBody body) =>
        TooLong("revisionId", body.RevisionId, HumanLimits.MaxIdChars);

    public static string? FirstOffender(AssigneesBody body)
    {
        if (Fields.TooMany("uids", body.Uids, HumanLimits.MaxAssignees) is { } tooMany)
        {
            return tooMany;
        }

        for (var index = 0; index < body.Uids.Count; index++)
        {
            if (TooLong($"uids[{index}]", body.Uids[index], HumanLimits.MaxIdChars) is { } offence)
            {
                return offence;
            }
        }

        return null;
    }

    /// <summary>
    /// The vocabulary is checked here rather than only at the switch that acts
    /// on it, so an unknown status is refused before the record is read.
    /// </summary>
    public static string? FirstOffender(RequestResolveBody body) =>
        Fields.NotOneOf("status", body.Status, RequestStatus.InProgress, RequestStatus.Fulfilled)
        ?? TooLong("articleId", body.ArticleId, HumanLimits.MaxIdChars);

    public static string? FirstOffender(HelpfulnessBody body) =>
        Fields.NotDefined("reason", body.Reason);

    private static string? TooLong(string field, string? value, int max) =>
        Fields.TooLong(field, value, max);
}

/// <summary>The statuses an article request can be moved to.</summary>
internal static class RequestStatus
{
    public const string InProgress = "in_progress";
    public const string Fulfilled = "fulfilled";
}

public sealed record AssigneesBody(IReadOnlyList<string> Uids);
public sealed record VerdictBody(string Kind, string? Comment);
public sealed record RevisionBody(string RevisionId);
public sealed record FeedbackBody(string Message);
public sealed record RequestBody(string Topic, string Query, string? Context);
/// <summary>
/// A merge patch over the editable profile fields. Every field is optional by
/// construction: an absent one keeps what is stored, and a null clears it.
/// </summary>
public sealed record ProfilePatchBody
{
    public Patched<string> DisplayName { get; init; }
    public Patched<string> Title { get; init; }
    public Patched<string> Credentials { get; init; }
    public Patched<string> Bio { get; init; }
    public Patched<bool?> DisplayConsent { get; init; }
}
public sealed record RequestResolveBody(string Status, string? ArticleId);
public sealed record HelpfulnessBody(bool Helpful, UnhelpfulReason? Reason);
