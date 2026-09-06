namespace Kebab.Domain;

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

/// <summary>
/// Intrinsic pixel size of a stored image asset, measured once at ingest. The
/// reader needs it to reserve the right box before the bytes arrive; without
/// it every screenshot pushes the text below it down as it loads.
/// </summary>
public sealed record AssetSize(string Key, int Width, int Height);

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

    /// <summary>
    /// Empty for revisions stored before sizes were measured, and for assets
    /// that are not raster images. Consumers treat a missing entry as unknown
    /// rather than as zero.
    /// </summary>
    public IReadOnlyList<AssetSize> AssetSizes { get; init; } = [];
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
        string createdBy,
        IReadOnlyList<AssetSize>? assetSizes = null)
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
            AssetSizes = assetSizes ?? [],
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
    string CreatedBy,
    IReadOnlyList<AssetSize>? AssetSizes = null)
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
            CreatedBy,
            AssetSizes);
}
