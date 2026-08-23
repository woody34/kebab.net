using Kebab.Domain;
using MongoDB.Bson.Serialization.Attributes;

namespace Kebab.Infrastructure.Mongo;

public sealed class ArticleDocument
{
    [BsonId]
    public string Id { get; set; } = "";

    public string Slug { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string? PublishedRevisionId { get; set; }
    public List<RevisionDocument> Revisions { get; set; } = [];
    public List<AuditDocument> Audit { get; set; } = [];

    public static ArticleDocument From(Article article)
    {
        var state = article.ToState();
        return new ArticleDocument
        {
            Id = state.Id,
            Slug = state.Slug,
            Category = state.Category,
            Title = state.Title,
            PublishedRevisionId = state.PublishedRevisionId,
            Revisions = state.Revisions.Select(RevisionDocument.From).ToList(),
            Audit = state.Audit.Select(AuditDocument.From).ToList(),
        };
    }

    public Article ToArticle() =>
        Article.FromState(new ArticleState(
            Id,
            Slug,
            Category,
            Title,
            PublishedRevisionId,
            Revisions.Select(revision => revision.ToRevision()).ToList(),
            Audit.Select(entry => entry.ToEntry()).ToList()));
}

public sealed class RevisionDocument
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string Body { get; set; } = "";
    public string? SourceRunId { get; set; }
    public string? FeatureFlag { get; set; }
    public List<string> Tags { get; set; } = [];
    public List<string> RelatedSlugs { get; set; } = [];
    public List<string> AssetKeys { get; set; } = [];
    public List<NotificationDocument> Notifications { get; set; } = [];
    public List<CitationDocument> Standards { get; set; } = [];
    public string? Version { get; set; }
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";

    public static RevisionDocument From(ArticleRevision revision) =>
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
            Notifications = revision.Notifications.Select(NotificationDocument.From).ToList(),
            Standards = revision.Standards.Select(CitationDocument.From).ToList(),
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

public sealed class NotificationDocument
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

    public static NotificationDocument From(RevisionNotification note) =>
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

public sealed class CitationDocument
{
    public string Reference { get; set; } = "";
    public string Claim { get; set; } = "";
    public string? Note { get; set; }
    public uint? StepIndex { get; set; }

    public static CitationDocument From(StandardCitation citation) =>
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

public sealed class AuditDocument
{
    public string RevisionId { get; set; } = "";
    public string Event { get; set; } = "";
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string? CreatedByName { get; set; }
    public List<string> OverrideReasons { get; set; } = [];

    public static AuditDocument From(AuditEntry entry) =>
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
