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
    IReadOnlyList<PublishedVersionDto> VersionHistory);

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
    string? UpdatedAt);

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

public sealed record ReviewDetailDto(
    object Article,
    string? PublishedBody,
    string? ProposedBody,
    ReviewDto? Review,
    IReadOnlyList<AuditDto> Audit);

public sealed record SessionDto(string Uid, string? Name, IReadOnlyList<string> Roles);

public sealed record ProfileDto(
    string Uid,
    string DisplayName,
    string? Title,
    string? Credentials,
    string? Bio,
    string? PhotoKey,
    bool DisplayConsent);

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
    string? RedactedAt);

public sealed record ArticleRequestDto(
    string Id,
    string Title,
    string Reason,
    string Status);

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

    public static PublishedArticleDto Published(
        Article article,
        VerificationEntry? verification)
    {
        var live = article.PublishedRevision()!;
        var status = verification is null
            ? null
            : new VerificationDto(verification.Outcome.Label(), verification.RunId, verification.ReportedAt);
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
            VersionHistory.Derive(article).Select(version =>
                new PublishedVersionDto(version.Version, version.PublishedAt, version.Current)).ToList());
    }

    public static ReviewQueueItemDto QueueItem(Article article, ArticleStatus status)
    {
        var revision = article.Revisions().LastOrDefault(candidate => candidate.Status == status)
            ?? article.Revisions().LastOrDefault();
        return new ReviewQueueItemDto(
            article.Id,
            article.Slug,
            article.Title,
            article.Category,
            status.Label(),
            revision?.CreatedAt);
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
        new(session.Uid, session.Name, session.Roles.Select(role => role.Label()).ToList());

    public static ProfileDto Profile(UserProfile profile) =>
        new(
            profile.Uid,
            profile.DisplayName,
            profile.Title,
            profile.Credentials,
            profile.Bio,
            profile.PhotoKey,
            profile.DisplayConsent);

    public static InboxItemDto Inbox(InboxNotification notification) =>
        new(
            notification.Id,
            notification.Kind.Label(),
            notification.ArticleTitle,
            notification.Summary,
            $"/articles/{notification.Slug}",
            notification.ReadAt,
            notification.CreatedAt);

    public static FeedbackItemDto Feedback(ArticleFeedback feedback) =>
        new(feedback.Id, feedback.Slug, feedback.Message, feedback.CreatedAt, feedback.RedactedAt);

    public static ArticleRequestDto Request(ArticleRequest request) =>
        new(request.Id, request.Topic, request.Query, request.Status.Label());

    private static ReleaseChangesDto? MapChanges(ReleaseChanges? changes) =>
        changes is null
            ? null
            : new ReleaseChangesDto(changes.PreviousVersion, changes.CurrentVersion, changes.ChangedSections);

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
