using System.Text.Json;
using System.Text.Json.Serialization;
using Kebab.Domain;

namespace Kebab.Infrastructure.Sql;

internal static class SqlJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) where T : new() =>
        JsonSerializer.Deserialize<T>(json, Options) ?? new T();
}


public sealed class ArticleRow
{
    public string Id { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string? PublishedRevisionId { get; set; }
    public string RevisionsJson { get; set; } = "[]";
    public string AuditJson { get; set; } = "[]";

    public static ArticleRow From(Article article)
    {
        var state = article.ToState();
        return new ArticleRow
        {
            Id = state.Id,
            Slug = state.Slug,
            Category = state.Category,
            Title = state.Title,
            PublishedRevisionId = state.PublishedRevisionId,
            RevisionsJson = SqlJson.Serialize(state.Revisions.Select(RevisionRow.From).ToList()),
            AuditJson = SqlJson.Serialize(state.Audit.Select(AuditRow.From).ToList()),
        };
    }

    public Article ToArticle() =>
        Article.FromState(new ArticleState(
            Id,
            Slug,
            Category,
            Title,
            PublishedRevisionId,
            SqlJson.Deserialize<List<RevisionRow>>(RevisionsJson).Select(revision => revision.ToRevision()).ToList(),
            SqlJson.Deserialize<List<AuditRow>>(AuditJson).Select(entry => entry.ToEntry()).ToList()));

    public void CopyFrom(ArticleRow other)
    {
        Slug = other.Slug;
        Category = other.Category;
        Title = other.Title;
        PublishedRevisionId = other.PublishedRevisionId;
        RevisionsJson = other.RevisionsJson;
        AuditJson = other.AuditJson;
    }
}

public sealed class RevisionRow
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string Body { get; set; } = "";
    public string? SourceRunId { get; set; }
    public string? FeatureFlag { get; set; }
    public List<string> Tags { get; set; } = [];
    public List<string> RelatedSlugs { get; set; } = [];
    public List<string> AssetKeys { get; set; } = [];
    public List<NotificationRow> Notifications { get; set; } = [];
    public List<CitationRow> Standards { get; set; } = [];
    public string? Version { get; set; }
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";

    public static RevisionRow From(ArticleRevision revision) =>
        new()
        {
            Id = revision.Id,
            Status = revision.Status.ToString(),
            Body = revision.Body,
            SourceRunId = revision.SourceRunId,
            FeatureFlag = revision.FeatureFlag,
            Tags = [.. revision.Tags],
            RelatedSlugs = [.. revision.RelatedSlugs],
            AssetKeys = [.. revision.AssetKeys],
            Notifications = revision.Notifications.Select(NotificationRow.From).ToList(),
            Standards = revision.Standards.Select(CitationRow.From).ToList(),
            Version = revision.Version,
            CreatedAt = revision.CreatedAt,
            CreatedBy = revision.CreatedBy,
        };

    public ArticleRevision ToRevision() =>
        ArticleRevision.Rehydrate(
            Id,
            Enum.Parse<ArticleStatus>(Status),
            Body,
            SourceRunId,
            FeatureFlag,
            Tags,
            RelatedSlugs,
            AssetKeys,
            Notifications.Select(note => note.ToNotification()).ToList(),
            Standards.Select(citation => citation.ToCitation()).ToList(),
            Version,
            CreatedAt,
            CreatedBy);
}

public sealed class NotificationRow
{
    public uint StepIndex { get; set; }
    public string Channel { get; set; } = "";
    public string? TemplateId { get; set; }
    public string? Subject { get; set; }
    public string RecipientRole { get; set; } = "";
    public string PayloadFilename { get; set; } = "";
    public string? PayloadJson { get; set; }
    public string? PreviewHtml { get; set; }
    public string? TemplateVersion { get; set; }

    public static NotificationRow From(RevisionNotification note) =>
        new()
        {
            StepIndex = note.StepIndex,
            Channel = note.Channel.ToString(),
            TemplateId = note.TemplateId,
            Subject = note.Subject,
            RecipientRole = note.RecipientRole,
            PayloadFilename = note.PayloadFilename,
            PayloadJson = note.PayloadJson,
            PreviewHtml = note.PreviewHtml,
            TemplateVersion = note.TemplateVersion,
        };

    public RevisionNotification ToNotification() =>
        new(
            StepIndex,
            Enum.Parse<NotificationChannel>(Channel),
            TemplateId,
            Subject,
            RecipientRole,
            PayloadFilename,
            PayloadJson,
            PreviewHtml,
            TemplateVersion);
}

public sealed class CitationRow
{
    public string Reference { get; set; } = "";
    public string Claim { get; set; } = "";
    public string? Note { get; set; }
    public uint? StepIndex { get; set; }

    public static CitationRow From(StandardCitation citation) =>
        new()
        {
            Reference = citation.Reference,
            Claim = citation.Claim.ToString(),
            Note = citation.Note,
            StepIndex = citation.StepIndex,
        };

    public StandardCitation ToCitation() =>
        new(Reference, Enum.Parse<StandardClaim>(Claim), Note, StepIndex);
}

public sealed class AuditRow
{
    public string RevisionId { get; set; } = "";
    public string Event { get; set; } = "";
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string? CreatedByName { get; set; }
    public List<string> OverrideReasons { get; set; } = [];

    public static AuditRow From(AuditEntry entry) =>
        new()
        {
            RevisionId = entry.RevisionId,
            Event = entry.Event.ToString(),
            FromStatus = entry.FromStatus?.ToString(),
            ToStatus = entry.ToStatus.ToString(),
            CreatedAt = entry.CreatedAt,
            CreatedBy = entry.CreatedBy,
            CreatedByName = entry.CreatedByName,
            OverrideReasons = [.. entry.OverrideReasons],
        };

    public AuditEntry ToEntry() =>
        new(
            RevisionId,
            Enum.Parse<ArticleEventType>(Event),
            FromStatus is null ? null : Enum.Parse<ArticleStatus>(FromStatus),
            Enum.Parse<ArticleStatus>(ToStatus),
            CreatedAt,
            CreatedBy,
            CreatedByName,
            OverrideReasons);
}

public sealed class ReviewRow
{
    public string Id { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? BaseRevisionId { get; set; }
    public string HeadRevisionId { get; set; } = "";
    public List<string> CommitRevisionIds { get; set; } = [];
    public List<string> Assignees { get; set; } = [];
    public string VerdictsJson { get; set; } = "[]";
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";

    public static ReviewRow From(Review review) =>
        new()
        {
            Id = review.Id,
            ArticleId = review.ArticleId,
            Slug = review.Slug,
            BaseRevisionId = review.BaseRevisionId,
            HeadRevisionId = review.HeadRevisionId,
            CommitRevisionIds = [.. review.CommitRevisionIds],
            Assignees = [.. review.Assignees],
            VerdictsJson = SqlJson.Serialize(review.Verdicts.Select(VerdictRow.From).ToList()),
            CreatedAt = review.CreatedAt,
            CreatedBy = review.CreatedBy,
        };

    public Review ToReview() =>
        Review.Rehydrate(
            Id,
            ArticleId,
            Slug,
            BaseRevisionId,
            HeadRevisionId,
            CommitRevisionIds,
            Assignees,
            SqlJson.Deserialize<List<VerdictRow>>(VerdictsJson).Select(verdict => verdict.ToVerdict()).ToList(),
            CreatedAt,
            CreatedBy);

    public void CopyFrom(ReviewRow other)
    {
        ArticleId = other.ArticleId;
        Slug = other.Slug;
        BaseRevisionId = other.BaseRevisionId;
        HeadRevisionId = other.HeadRevisionId;
        CommitRevisionIds = other.CommitRevisionIds;
        Assignees = other.Assignees;
        VerdictsJson = other.VerdictsJson;
        CreatedAt = other.CreatedAt;
        CreatedBy = other.CreatedBy;
    }
}

public sealed class VerdictRow
{
    public string Kind { get; set; } = "";
    public string ActorUid { get; set; } = "";
    public string? ActorName { get; set; }
    public List<string> ActorRoles { get; set; } = [];
    public string RevisionId { get; set; } = "";
    public string? Comment { get; set; }
    public string CreatedAt { get; set; } = "";

    public static VerdictRow From(Verdict verdict) =>
        new()
        {
            Kind = verdict.Kind.ToString(),
            ActorUid = verdict.Actor.Uid,
            ActorName = verdict.Actor.Name,
            ActorRoles = verdict.Actor.Roles.Select(role => role.ToString()).ToList(),
            RevisionId = verdict.RevisionId,
            Comment = verdict.Comment,
            CreatedAt = verdict.CreatedAt,
        };

    public Verdict ToVerdict() =>
        new(
            Enum.Parse<VerdictType>(Kind),
            new Actor(ActorUid, ActorName, ActorRoles.Select(Enum.Parse<Role>).ToList()),
            RevisionId,
            Comment,
            CreatedAt);
}

public sealed class VerificationRow
{
    public string Slug { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string? RunId { get; set; }
    public string ReportedAt { get; set; } = "";

    public static VerificationRow From(VerificationEntry entry) =>
        new()
        {
            Slug = entry.Slug,
            Outcome = entry.Outcome.ToString(),
            RunId = entry.RunId,
            ReportedAt = entry.ReportedAt,
        };

    public VerificationEntry ToEntry() =>
        new(Slug, Enum.Parse<VerificationOutcome>(Outcome), RunId, ReportedAt);
}

public sealed class BookmarkRow
{
    public string Id { get; set; } = "";
    public string Uid { get; set; } = "";
    public string Slug { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static BookmarkRow From(Bookmark bookmark) =>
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

public sealed class SubscriptionRow
{
    public string Id { get; set; } = "";
    public string Uid { get; set; } = "";
    public string Category { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string? RedactedAt { get; set; }

    public static SubscriptionRow From(CategorySubscription subscription) =>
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

public sealed class FeedbackRow
{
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

    public static FeedbackRow From(ArticleFeedback feedback) =>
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

public sealed class ArticleRequestRow
{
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

    public static ArticleRequestRow From(ArticleRequest request) =>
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

public sealed class InboxRow
{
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

    public static InboxRow From(InboxNotification notification) =>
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

public sealed class ProfileRow
{
    public string Uid { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? Title { get; set; }
    public string? Credentials { get; set; }
    public string? Bio { get; set; }
    public string? PhotoKey { get; set; }
    public bool DisplayConsent { get; set; }
    public string? RedactedAt { get; set; }

    public static ProfileRow From(UserProfile profile) =>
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

public sealed class HelpfulnessRow
{
    public string Id { get; set; } = "";
    public string Slug { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string RevisionId { get; set; } = "";
    public bool Helpful { get; set; }
    public string? Reason { get; set; }
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string CreatedAt { get; set; } = "";

    public static HelpfulnessRow From(HelpfulnessVote vote) =>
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

public sealed class PrintAuditRow
{
    public string Id { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string RevisionId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Uid { get; set; } = "";
    public string? Name { get; set; }
    public string PrintedAt { get; set; } = "";

    public static PrintAuditRow From(PrintAudit entry) =>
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


public sealed class AppearanceRow
{
    public string Id { get; set; } = "site";
    public string Json { get; set; } = "{}";
}
