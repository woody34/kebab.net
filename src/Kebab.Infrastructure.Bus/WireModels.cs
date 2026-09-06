using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

internal sealed record EmptyQuery;
internal sealed record IdQuery(string Id);
internal sealed record SlugQuery(string Slug);
internal sealed record UidQuery(string Uid);
internal sealed record UidSlugQuery(string Uid, string Slug);
internal sealed record UidCategoryQuery(string Uid, string Category);
internal sealed record CategoryQuery(string Category);
internal sealed record StatusQuery(ArticleStatus Status);
internal sealed record SlugsQuery(IReadOnlyList<string> Slugs);
internal sealed record ArticleIdQuery(string ArticleId);

internal sealed record ArticleWire(
    string Id,
    string Slug,
    string Category,
    string Title,
    string? PublishedRevisionId,
    IReadOnlyList<RevisionWire> Revisions,
    IReadOnlyList<AuditEntry> Audit)
{
    public static ArticleWire From(Article article)
    {
        var state = article.ToState();
        return new(
            state.Id,
            state.Slug,
            state.Category,
            state.Title,
            state.PublishedRevisionId,
            state.Revisions.Select(RevisionWire.From).ToList(),
            state.Audit);
    }

    public Article ToArticle() =>
        Article.FromState(new ArticleState(
            Id,
            Slug,
            Category,
            Title,
            PublishedRevisionId,
            Revisions.Select(revision => revision.ToRevision()).ToList(),
            Audit));
}

internal sealed record RevisionWire(
    string Id,
    ArticleStatus Status,
    string Body,
    string? SourceRunId,
    string? FeatureFlag,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> RelatedSlugs,
    IReadOnlyList<string> AssetKeys,
    IReadOnlyList<RevisionNotification> Notifications,
    IReadOnlyList<StandardCitation> Standards,
    string? Version,
    string CreatedAt,
    string CreatedBy,
    // Defaulted so a revision persisted before sizes existed still deserialises.
    IReadOnlyList<AssetSize>? AssetSizes = null)
{
    public static RevisionWire From(ArticleRevision revision) =>
        new(
            revision.Id,
            revision.Status,
            revision.Body,
            revision.SourceRunId,
            revision.FeatureFlag,
            revision.Tags,
            revision.RelatedSlugs,
            revision.AssetKeys,
            revision.Notifications,
            revision.Standards,
            revision.Version,
            revision.CreatedAt,
            revision.CreatedBy,
            revision.AssetSizes);

    public ArticleRevision ToRevision() =>
        ArticleRevision.Rehydrate(
            Id,
            Status,
            Body,
            SourceRunId,
            FeatureFlag,
            Tags,
            RelatedSlugs,
            AssetKeys,
            Notifications,
            Standards,
            Version,
            CreatedAt,
            CreatedBy,
            AssetSizes);
}

internal sealed record ReviewWire(
    string Id,
    string ArticleId,
    string Slug,
    string? BaseRevisionId,
    string HeadRevisionId,
    IReadOnlyList<string> CommitRevisionIds,
    IReadOnlyList<string> Assignees,
    IReadOnlyList<Verdict> Verdicts,
    string CreatedAt,
    string CreatedBy)
{
    public static ReviewWire From(Review review) =>
        new(
            review.Id,
            review.ArticleId,
            review.Slug,
            review.BaseRevisionId,
            review.HeadRevisionId,
            review.CommitRevisionIds,
            review.Assignees,
            review.Verdicts,
            review.CreatedAt,
            review.CreatedBy);

    public Review ToReview() =>
        Review.Rehydrate(
            Id,
            ArticleId,
            Slug,
            BaseRevisionId,
            HeadRevisionId,
            CommitRevisionIds,
            Assignees,
            Verdicts,
            CreatedAt,
            CreatedBy);
}

internal sealed record BookmarkWire(
    string Id,
    string Uid,
    string Slug,
    string CreatedAt,
    string? RedactedAt)
{
    public static BookmarkWire From(Bookmark bookmark) =>
        new(bookmark.Id, bookmark.Uid, bookmark.Slug, bookmark.CreatedAt, bookmark.RedactedAt);

    public Bookmark ToBookmark() => Bookmark.Rehydrate(Id, Uid, Slug, CreatedAt, RedactedAt);
}

internal sealed record SubscriptionWire(
    string Id,
    string Uid,
    string Category,
    string CreatedAt,
    string? RedactedAt)
{
    public static SubscriptionWire From(CategorySubscription subscription) =>
        new(subscription.Id, subscription.Uid, subscription.Category, subscription.CreatedAt, subscription.RedactedAt);

    public CategorySubscription ToSubscription() =>
        CategorySubscription.Rehydrate(Id, Uid, Category, CreatedAt, RedactedAt);
}

internal sealed record FeedbackWire(
    string Id,
    string Slug,
    string ArticleId,
    string RevisionId,
    string Message,
    string Uid,
    string? Name,
    string CreatedAt,
    string? RedactedAt,
    string? ResolvedAt,
    string? ResolvedByUid)
{
    public static FeedbackWire From(ArticleFeedback feedback) =>
        new(
            feedback.Id,
            feedback.Slug,
            feedback.ArticleId,
            feedback.RevisionId,
            feedback.Message,
            feedback.Uid,
            feedback.Name,
            feedback.CreatedAt,
            feedback.RedactedAt,
            feedback.ResolvedAt,
            feedback.ResolvedByUid);

    public ArticleFeedback ToFeedback() =>
        ArticleFeedback.Rehydrate(
            Id, Slug, ArticleId, RevisionId, Message, Uid, Name, CreatedAt, RedactedAt, ResolvedAt, ResolvedByUid);
}

internal sealed record ArticleRequestWire(
    string Id,
    string Topic,
    string Query,
    string? Context,
    string Uid,
    string? Name,
    ArticleRequestStatus Status,
    string? ArticleId,
    string? TriagedByUid,
    string CreatedAt,
    string? RedactedAt)
{
    public static ArticleRequestWire From(ArticleRequest request) =>
        new(
            request.Id,
            request.Topic,
            request.Query,
            request.Context,
            request.Uid,
            request.Name,
            request.Status,
            request.ArticleId,
            request.TriagedByUid,
            request.CreatedAt,
            request.RedactedAt);

    public ArticleRequest ToRequest() =>
        ArticleRequest.Rehydrate(
            Id, Topic, Query, Context, Uid, Name, Status, ArticleId, TriagedByUid, CreatedAt, RedactedAt);
}

internal sealed record InboxWire(
    string Id,
    string RecipientUid,
    NotificationKind Kind,
    string ArticleId,
    string Slug,
    string ArticleTitle,
    string? ReviewId,
    string? RevisionId,
    string? ActorUid,
    string? ActorName,
    string Summary,
    string? ReadAt,
    string CreatedAt,
    string? RedactedAt)
{
    public static InboxWire From(InboxNotification notification) =>
        new(
            notification.Id,
            notification.RecipientUid,
            notification.Kind,
            notification.ArticleId,
            notification.Slug,
            notification.ArticleTitle,
            notification.ReviewId,
            notification.RevisionId,
            notification.ActorUid,
            notification.ActorName,
            notification.Summary,
            notification.ReadAt,
            notification.CreatedAt,
            notification.RedactedAt);

    public InboxNotification ToNotification() =>
        InboxNotification.Rehydrate(
            Id,
            RecipientUid,
            Kind,
            ArticleId,
            Slug,
            ArticleTitle,
            ReviewId,
            RevisionId,
            ActorUid,
            ActorName,
            Summary,
            ReadAt,
            CreatedAt,
            RedactedAt);
}

internal sealed record ProfileWire(
    string Uid,
    string DisplayName,
    string? Title,
    string? Credentials,
    string? Bio,
    string? PhotoKey,
    bool DisplayConsent,
    string? RedactedAt)
{
    public static ProfileWire From(UserProfile profile) =>
        new(
            profile.Uid,
            profile.DisplayName,
            profile.Title,
            profile.Credentials,
            profile.Bio,
            profile.PhotoKey,
            profile.DisplayConsent,
            profile.RedactedAt);

    public UserProfile ToProfile() =>
        UserProfile.Rehydrate(Uid, DisplayName, Title, Credentials, Bio, PhotoKey, DisplayConsent, RedactedAt);
}


internal sealed record AppearanceWire(string Json)
{
    public static AppearanceWire From(SiteAppearance appearance) =>
        new(System.Text.Json.JsonSerializer.Serialize(appearance));

    public SiteAppearance ToAppearance() =>
        System.Text.Json.JsonSerializer.Deserialize<SiteAppearance>(Json) ?? SiteAppearance.Empty;
}

internal sealed record ObjectPutWire(string Key, string Bytes);

internal sealed record ObjectGetWire(string Key);

internal sealed record ObjectBody(string? Bytes);

internal sealed record AuthSignInWire(string Email, string Password);

internal sealed record AuthVerifyWire(string Token);

internal sealed record SessionWire(string Uid, string? Name, string? Email, IReadOnlyList<string> Roles)
{
    public Session ToSession()
    {
        var roles = Roles
            .Select(Kebab.Domain.Roles.Named)
            .OfType<Role>()
            .ToList();
        return new Session(Uid, Name, roles, Email);
    }

    public static SessionWire From(Session session) =>
        new(
            session.Uid,
            session.Name,
            session.Email,
            session.Roles.Select(role => role.Label()).ToList());
}
