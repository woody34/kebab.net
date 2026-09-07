using Kebab.Domain;

namespace Kebab.Api;

public sealed record ArticleSummaryDto(
    string ArticleId,
    string Slug,
    string Title,
    string Category,
    string? Version,
    string? PublishedAt,
    IReadOnlyList<string> Tags,
    bool Stale);

public sealed record ArticleListDto(IReadOnlyList<ArticleSummaryDto> Articles);

public sealed record VerificationDto(string Outcome, string? RunId, string ReportedAt);

public sealed record PublishedArticleDto(
    string ArticleId,
    string Slug,
    string Title,
    string Category,
    string RevisionId,
    string Body,
    string? Version,
    string CreatedAt,
    string? PublishedAt,
    string? SourceRunId,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> RelatedSlugs,
    VerificationDto? Verification,
    bool Stale,
    ReleaseChangesDto? ReleaseChanges,
    IReadOnlyList<PublishedVersionDto> VersionHistory,
    BylineDto? Byline,
    IReadOnlyList<ImageSizeDto> Images);

/// <summary>
/// Intrinsic size of one image referenced by the body, keyed by the URL that
/// appears in it. The reader uses it to reserve the box before the bytes land
/// and to stop asking for derivatives wider than the original.
/// </summary>
public sealed record ImageSizeDto(string Url, int Width, int Height);

public sealed record BylineDto(string Name, string? Title, string? PhotoUrl, string Initials);

public sealed record ReleaseChangesDto(
    string? PreviousVersion,
    string? CurrentVersion,
    IReadOnlyList<string> ChangedSections);

public sealed record PublishedVersionDto(string? Version, string PublishedAt, bool Current);

public sealed record ReviewQueueItemDto(
    string ArticleId,
    string Slug,
    string Title,
    string Category,
    string Status,
    string? UpdatedAt,
    int NoteCount,
    string? Version,
    string? StaleReason);

public sealed record ReviewQueueDto(
    IReadOnlyList<ReviewQueueItemDto> InReview,
    IReadOnlyList<ReviewQueueItemDto> AwaitingPublish,
    IReadOnlyList<ReviewQueueItemDto> NeedsReverification);

public sealed record VerdictDto(
    string Kind,
    string Actor,
    string? ActorName,
    string? Comment,
    string RevisionId,
    string CreatedAt);

public sealed record MergeDto(
    IReadOnlyList<string> Approvals,
    IReadOnlyList<string> ChangesRequested,
    uint ApprovalsRemaining,
    IReadOnlyList<string> UnmetReasons,
    bool OverrideRequired);

public sealed record ReviewDto(
    string Id,
    string State,
    string HeadRevisionId,
    IReadOnlyList<string> Assignees,
    IReadOnlyList<VerdictDto> Verdicts,
    MergeDto Merge);

public sealed record AuditDto(
    string RevisionId,
    string Event,
    string? FromStatus,
    string ToStatus,
    string CreatedAt,
    string CreatedBy,
    string? CreatedByName,
    IReadOnlyList<string> OverrideReasons);

public sealed record ArticleRefDto(string Id, string Slug, string Title, string Category);

public sealed record ReviewDetailDto(
    ArticleRefDto Article,
    string? PublishedBody,
    string? ProposedBody,
    ReviewDto? Review,
    IReadOnlyList<AuditDto> Audit,
    IReadOnlyList<PublishedVersionDto> Versions,
    string? ProposedVersion,
    string? ProposedSourceRunId,
    string? PublishedVersion,
    IReadOnlyList<ImageSizeDto> Images);

public sealed record SessionDto(string Uid, string? Name, string? Email, IReadOnlyList<string> Roles);

public sealed record ProfileDto(
    string Uid,
    string DisplayName,
    string? Title,
    string? Credentials,
    string? Bio,
    string? PhotoKey,
    string? PhotoUrl,
    bool DisplayConsent);

public sealed record BookmarkDto(string Slug);

public sealed record SubscriptionDto(string Category);

public sealed record InboxItemDto(
    string Id,
    string Kind,
    string Title,
    string Body,
    string? Href,
    string? ReadAt,
    string CreatedAt);

public sealed record FeedbackItemDto(
    string Id,
    string ArticleSlug,
    string Body,
    string CreatedAt,
    string? RedactedAt,
    string? ResolvedAt);

public sealed record ArticleRequestDto(
    string Id,
    string Title,
    string Reason,
    string Status,
    string? RedactedAt);

public static class HumanMaps
{
    public static ArticleSummaryDto Summary(Article article, VerificationEntry? verification) =>
        new(
            article.Id,
            article.Slug,
            article.Title,
            article.Category,
            article.PublishedRevision()?.Version,
            PublishedAt(article),
            article.PublishedRevision()?.Tags ?? [],
            verification?.Outcome == VerificationOutcome.Failed);

    /// <summary>
    /// Sizes for every raster asset a revision stored, addressed the way the
    /// body addresses them. Revisions ingested before sizes were measured
    /// contribute nothing, and the reader treats that as unknown.
    /// </summary>
    public static IReadOnlyList<ImageSizeDto> ImageSizes(
        IAssetStore assets,
        params ArticleRevision?[] revisions)
    {
        var seen = new Dictionary<string, ImageSizeDto>(StringComparer.Ordinal);
        foreach (var size in revisions.OfType<ArticleRevision>().SelectMany(r => r.AssetSizes))
        {
            var url = assets.UrlFor(size.Key);
            seen.TryAdd(url, new ImageSizeDto(url, size.Width, size.Height));
        }

        return [.. seen.Values];
    }

    public static PublishedArticleDto Published(
        Article article,
        VerificationEntry? verification,
        IAssetStore assets,
        BylineDto? byline = null)
    {
        var live = article.PublishedRevision()!;
        var status = verification is null
            ? null
            : new VerificationDto(verification.Outcome.Wire(), verification.RunId, verification.ReportedAt);
        return new PublishedArticleDto(
            article.Id,
            article.Slug,
            article.Title,
            article.Category,
            live.Id,
            live.Body,
            live.Version,
            live.CreatedAt,
            PublishedAt(article),
            live.SourceRunId,
            live.Tags,
            live.RelatedSlugs,
            status,
            verification?.Outcome == VerificationOutcome.Failed,
            MapChanges(ReleaseChangeSet.Derive(article)),
            Versions(article),
            byline,
            ImageSizes(assets, live));
    }

    public static ReviewQueueItemDto QueueItem(
        Article article,
        ArticleStatus status,
        int noteCount = 0,
        string? staleReason = null)
    {
        var revision = LatestMatching(article.Revisions(), status);
        return new ReviewQueueItemDto(
            article.Id,
            article.Slug,
            article.Title,
            article.Category,
            status.Label(),
            revision?.CreatedAt,
            noteCount,
            revision?.Version,
            staleReason);
    }

    public static ReviewDto? Review(Review? review, Article article, MergePolicy policy)
    {
        if (review is null)
        {
            return null;
        }

        var merge = MergeGate.Derive(review, policy);
        return new ReviewDto(
            review.Id,
            Reviews.DeriveState(review, article).Label(),
            review.HeadRevisionId,
            review.Assignees,
            review.Verdicts.Select(verdict => new VerdictDto(
                verdict.Kind.ToString(),
                verdict.Actor.Uid,
                verdict.Actor.Name,
                verdict.Comment,
                verdict.RevisionId,
                verdict.CreatedAt)).ToList(),
            new MergeDto(
                merge.Approvals,
                merge.ChangesRequested,
                merge.ApprovalsRemaining,
                merge.UnmetReasons,
                merge.OverrideRequired));
    }

    public static IReadOnlyList<AuditDto> Audit(Article article) =>
        article.Audit().Select(entry => new AuditDto(
            entry.RevisionId,
            entry.Event.Label(),
            entry.FromStatus?.Label(),
            entry.ToStatus.Label(),
            entry.CreatedAt,
            entry.CreatedBy,
            entry.CreatedByName,
            entry.OverrideReasons)).ToList();

    public static SessionDto Session(Session session) =>
        new(session.Uid, session.Name, session.Email, session.Roles.Select(role => role.Label()).ToList());

    public static ProfileDto Profile(UserProfile profile, string? photoUrl = null) =>
        new(
            profile.Uid,
            profile.DisplayName,
            profile.Title,
            profile.Credentials,
            profile.Bio,
            profile.PhotoKey,
            photoUrl,
            profile.DisplayConsent);

    public static IReadOnlyList<PublishedVersionDto> Versions(Article article) =>
        VersionHistory.Derive(article).Select(version =>
            new PublishedVersionDto(version.Version, version.PublishedAt, version.Current)).ToList();

    public static InboxItemDto Inbox(InboxNotification notification) =>
        new(
            notification.Id,
            notification.Kind.Wire(),
            notification.ArticleTitle,
            notification.Summary,
            $"/articles/{notification.Slug}",
            notification.ReadAt,
            notification.CreatedAt);

    public static FeedbackItemDto Feedback(ArticleFeedback feedback) =>
        new(feedback.Id, feedback.Slug, feedback.Message, feedback.CreatedAt, feedback.RedactedAt, feedback.ResolvedAt);

    public static ArticleRequestDto Request(ArticleRequest request) =>
        new(request.Id, request.Topic, request.Query, request.Status.Wire(), request.RedactedAt);

    private static ReleaseChangesDto? MapChanges(ReleaseChanges? changes) =>
        changes is null
            ? null
            : new ReleaseChangesDto(changes.PreviousVersion, changes.CurrentVersion, changes.ChangedSections);

    private static ArticleRevision? LatestMatching(
        IReadOnlyList<ArticleRevision> revisions,
        ArticleStatus status)
    {
        for (var index = revisions.Count - 1; index >= 0; index--)
        {
            if (revisions[index].Status == status)
            {
                return revisions[index];
            }
        }

        return revisions.Count > 0 ? revisions[^1] : null;
    }

    private static string? PublishedAt(Article article)
    {
        var live = article.PublishedRevision();
        if (live is null)
        {
            return null;
        }

        return article.Audit()
            .LastOrDefault(entry => entry.Event == ArticleEventType.Published && entry.RevisionId == live.Id)
            ?.CreatedAt;
    }
}
