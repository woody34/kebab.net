using Kebab.Domain;
using MongoDB.Bson.Serialization.Attributes;

namespace Kebab.Infrastructure.Mongo;

public sealed class BookmarkDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Uid { get; set; } = "";
    public string Slug { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static BookmarkDocument From(Bookmark bookmark) =>
        new()
        {
            Id = bookmark.Id,
            Uid = bookmark.Uid,
            Slug = bookmark.Slug,
            CreatedAt = bookmark.CreatedAt,
            RedactedAt = bookmark.RedactedAt,
        };

    public Bookmark ToRecord() => Bookmark.Rehydrate(Id, Uid, Slug, CreatedAt, RedactedAt);
}

public sealed class SubscriptionDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Uid { get; set; } = "";
    public string Category { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static SubscriptionDocument From(CategorySubscription subscription) =>
        new()
        {
            Id = subscription.Id,
            Uid = subscription.Uid,
            Category = subscription.Category,
            CreatedAt = subscription.CreatedAt,
            RedactedAt = subscription.RedactedAt,
        };

    public CategorySubscription ToRecord() =>
        CategorySubscription.Rehydrate(Id, Uid, Category, CreatedAt, RedactedAt);
}

public sealed class FeedbackDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Slug { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string RevisionId { get; set; } = "";
    public string Message { get; set; } = "";
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }
    public string? ResolvedAt { get; set; }
    public string? ResolvedByUid { get; set; }

    public static FeedbackDocument From(ArticleFeedback feedback) =>
        new()
        {
            Id = feedback.Id,
            Slug = feedback.Slug,
            ArticleId = feedback.ArticleId,
            RevisionId = feedback.RevisionId,
            Message = feedback.Message,
            Uid = feedback.Uid,
            Name = feedback.Name,
            CreatedAt = feedback.CreatedAt,
            RedactedAt = feedback.RedactedAt,
            ResolvedAt = feedback.ResolvedAt,
            ResolvedByUid = feedback.ResolvedByUid,
        };

    public ArticleFeedback ToRecord() =>
        ArticleFeedback.Rehydrate(
            Id, Slug, ArticleId, RevisionId, Message, Uid, Name, CreatedAt, RedactedAt, ResolvedAt, ResolvedByUid);
}

public sealed class ArticleRequestDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Topic { get; set; } = "";
    public string Query { get; set; } = "";
    public string? Context { get; set; }
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string Status { get; set; } = "";
    public string? ArticleId { get; set; }
    public string? TriagedByUid { get; set; }
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static ArticleRequestDocument From(ArticleRequest request) =>
        new()
        {
            Id = request.Id,
            Topic = request.Topic,
            Query = request.Query,
            Context = request.Context,
            Uid = request.Uid,
            Name = request.Name,
            Status = request.Status.ToString(),
            ArticleId = request.ArticleId,
            TriagedByUid = request.TriagedByUid,
            CreatedAt = request.CreatedAt,
            RedactedAt = request.RedactedAt,
        };

    public ArticleRequest ToRecord() =>
        ArticleRequest.Rehydrate(
            Id,
            Topic,
            Query,
            Context,
            Uid,
            Name,
            Enum.Parse<ArticleRequestStatus>(Status),
            ArticleId,
            TriagedByUid,
            CreatedAt,
            RedactedAt);
}

public sealed class InboxDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string RecipientUid { get; set; } = "";
    public string Kind { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string ArticleTitle { get; set; } = "";
    public string? ReviewId { get; set; }
    public string? RevisionId { get; set; }
    public string? ActorUid { get; set; }
    public string? ActorName { get; set; }
    public string Summary { get; set; } = "";
    public string? ReadAt { get; set; }
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static InboxDocument From(InboxNotification notification) =>
        new()
        {
            Id = notification.Id,
            RecipientUid = notification.RecipientUid,
            Kind = notification.Kind.ToString(),
            ArticleId = notification.ArticleId,
            Slug = notification.Slug,
            ArticleTitle = notification.ArticleTitle,
            ReviewId = notification.ReviewId,
            RevisionId = notification.RevisionId,
            ActorUid = notification.ActorUid,
            ActorName = notification.ActorName,
            Summary = notification.Summary,
            ReadAt = notification.ReadAt,
            CreatedAt = notification.CreatedAt,
            RedactedAt = notification.RedactedAt,
        };

    public InboxNotification ToRecord() =>
        InboxNotification.Rehydrate(
            Id,
            RecipientUid,
            Enum.Parse<NotificationKind>(Kind),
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

public sealed class ProfileDocument
{
    [BsonId]
    public string Uid { get; set; } = "";

    public string DisplayName { get; set; } = "";
    public string? Title { get; set; }
    public string? Credentials { get; set; }
    public string? Bio { get; set; }
    public string? PhotoKey { get; set; }
    public bool DisplayConsent { get; set; }
    public string? RedactedAt { get; set; }

    public static ProfileDocument From(UserProfile profile) =>
        new()
        {
            Uid = profile.Uid,
            DisplayName = profile.DisplayName,
            Title = profile.Title,
            Credentials = profile.Credentials,
            Bio = profile.Bio,
            PhotoKey = profile.PhotoKey,
            DisplayConsent = profile.DisplayConsent,
            RedactedAt = profile.RedactedAt,
        };

    public UserProfile ToRecord() =>
        UserProfile.Rehydrate(Uid, DisplayName, Title, Credentials, Bio, PhotoKey, DisplayConsent, RedactedAt);
}

public sealed class HelpfulnessDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Slug { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string RevisionId { get; set; } = "";
    public bool Helpful { get; set; }
    public string? Reason { get; set; }
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string CreatedAt { get; set; } = "";

    public static HelpfulnessDocument From(HelpfulnessVote vote) =>
        new()
        {
            Id = vote.Id,
            Slug = vote.Slug,
            ArticleId = vote.ArticleId,
            RevisionId = vote.RevisionId,
            Helpful = vote.Helpful,
            Reason = vote.Reason?.ToString(),
            Uid = vote.Uid,
            Name = vote.Name,
            CreatedAt = vote.CreatedAt,
        };

    public HelpfulnessVote ToRecord() =>
        new(
            Id,
            Slug,
            ArticleId,
            RevisionId,
            Helpful,
            Reason is null ? null : Enum.Parse<UnhelpfulReason>(Reason),
            Uid,
            Name,
            CreatedAt);
}

public sealed class PrintAuditDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string ArticleId { get; set; } = "";
    public string RevisionId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string PrintedAt { get; set; } = "";

    public static PrintAuditDocument From(PrintAudit entry) =>
        new()
        {
            Id = entry.Id,
            ArticleId = entry.ArticleId,
            RevisionId = entry.RevisionId,
            Kind = entry.Kind.ToString(),
            Uid = entry.Uid,
            Name = entry.Name,
            PrintedAt = entry.PrintedAt,
        };

    public PrintAudit ToRecord() =>
        new(Id, ArticleId, RevisionId, Enum.Parse<DistributionKind>(Kind), Uid, Name, PrintedAt);
}


public sealed class AppearanceDocument
{
    public string Id { get; set; } = "site";
    public string Json { get; set; } = "{}";
}
