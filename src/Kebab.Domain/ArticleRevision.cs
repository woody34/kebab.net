namespace Kebab.Domain;

public enum NotificationChannel
{
    Email,
    Sms,
    Slack,
}

public static class NotificationChannels
{
    public static string Label(this NotificationChannel channel) =>
        channel switch
        {
            NotificationChannel.Email => "Email",
            NotificationChannel.Sms => "Text message",
            NotificationChannel.Slack => "Slack",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };

    public static string Wire(this NotificationChannel channel) =>
        channel switch
        {
            NotificationChannel.Email => "email",
            NotificationChannel.Sms => "sms",
            NotificationChannel.Slack => "slack",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
}

public enum StandardClaim
{
    Supports,
    Enables,
    ProvidesEvidenceFor,
}

public static class StandardClaims
{
    public static string Wire(this StandardClaim claim) =>
        claim switch
        {
            StandardClaim.Supports => "supports",
            StandardClaim.Enables => "enables",
            StandardClaim.ProvidesEvidenceFor => "provides-evidence-for",
            _ => throw new ArgumentOutOfRangeException(nameof(claim), claim, null),
        };
}

public sealed record RevisionNotification(
    uint StepIndex,
    NotificationChannel Channel,
    string? TemplateId,
    string? Subject,
    string RecipientRole,
    string PayloadFilename,
    string? PayloadJson,
    string? PreviewHtml,
    string? TemplateVersion);

public sealed record StandardCitation(
    string Reference,
    StandardClaim Claim,
    string? Note,
    uint? StepIndex);

public sealed class ArticleRevision
{
    public required string Id { get; init; }
    public ArticleStatus Status { get; private set; }
    public required string Body { get; init; }
    public string? SourceRunId { get; init; }
    public string? FeatureFlag { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<string> RelatedSlugs { get; init; } = [];
    public IReadOnlyList<string> AssetKeys { get; init; } = [];
    public IReadOnlyList<RevisionNotification> Notifications { get; init; } = [];
    public IReadOnlyList<StandardCitation> Standards { get; init; } = [];
    public string? Version { get; private set; }
    public required string CreatedAt { get; init; }
    public required string CreatedBy { get; init; }

    public static ArticleRevision Rehydrate(
        string id,
        ArticleStatus status,
        string body,
        string? sourceRunId,
        string? featureFlag,
        IReadOnlyList<string> tags,
        IReadOnlyList<string> relatedSlugs,
        IReadOnlyList<string> assetKeys,
        IReadOnlyList<RevisionNotification> notifications,
        IReadOnlyList<StandardCitation> standards,
        string? version,
        string createdAt,
        string createdBy)
    {
        var revision = new ArticleRevision
        {
            Id = id,
            Body = body,
            SourceRunId = sourceRunId,
            FeatureFlag = featureFlag,
            Tags = tags,
            RelatedSlugs = relatedSlugs,
            AssetKeys = assetKeys,
            Notifications = notifications,
            Standards = standards,
            CreatedAt = createdAt,
            CreatedBy = createdBy,
        };
        revision.Status = status;
        revision.Version = version;
        return revision;
    }

    internal void MoveTo(ArticleStatus status, string? version)
    {
        Status = status;
        if (version is not null)
        {
            Version = version;
        }
    }
}

/// <summary>
/// A freshly generated revision. Status and version are not accepted from the caller.
/// </summary>
public sealed record NewRevision(
    string Id,
    string Body,
    string? SourceRunId,
    string? FeatureFlag,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> RelatedSlugs,
    IReadOnlyList<string> AssetKeys,
    IReadOnlyList<RevisionNotification> Notifications,
    IReadOnlyList<StandardCitation> Standards,
    string CreatedAt,
    string CreatedBy)
{
    public ArticleRevision ToRevision() =>
        ArticleRevision.Rehydrate(
            Id,
            ArticleStatus.InReview,
            Body,
            SourceRunId,
            FeatureFlag,
            Tags,
            RelatedSlugs,
            AssetKeys,
            Notifications,
            Standards,
            null,
            CreatedAt,
            CreatedBy);
}
