namespace Kebab.Domain;

public sealed class ArticleFeedback
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string ArticleId { get; init; }
    public required string RevisionId { get; init; }
    public string Message { get; private set; } = string.Empty;
    public required string Uid { get; init; }
    public string? Name { get; init; }
    public required string CreatedAt { get; init; }
    public string? RedactedAt { get; private set; }
    public string? ResolvedAt { get; private set; }
    public string? ResolvedByUid { get; private set; }

    public static ArticleFeedback New(
        string id,
        string slug,
        string articleId,
        string revisionId,
        string message,
        string uid,
        string? name,
        string createdAt) =>
        Rehydrate(id, slug, articleId, revisionId, message, uid, name, createdAt, null, null, null);

    public static ArticleFeedback Rehydrate(
        string id,
        string slug,
        string articleId,
        string revisionId,
        string message,
        string uid,
        string? name,
        string createdAt,
        string? redactedAt,
        string? resolvedAt,
        string? resolvedByUid) =>
        new()
        {
            Id = id,
            Slug = slug,
            ArticleId = articleId,
            RevisionId = revisionId,
            Message = message,
            Uid = uid,
            Name = name,
            CreatedAt = createdAt,
            RedactedAt = redactedAt,
            ResolvedAt = resolvedAt,
            ResolvedByUid = resolvedByUid,
        };

    public bool IsReadable() => RedactedAt is null;

    public void Redact(string at)
    {
        Message = string.Empty;
        RedactedAt = at;
    }

    public void Resolve(string adminUid, string at)
    {
        if (ResolvedAt is not null)
        {
            return;
        }

        ResolvedAt = at;
        ResolvedByUid = adminUid;
    }
}

public interface IFeedbackRepository
{
    Task<Result<ArticleFeedback, PortError>> Save(ArticleFeedback feedback);
    Task<Result<ArticleFeedback?, PortError>> FindById(string id);
    Task<Result<IReadOnlyList<ArticleFeedback>, PortError>> ListForTriage();
}

public enum ArticleRequestStatus
{
    Queued,
    InProgress,
    Fulfilled,
}

public static class ArticleRequestStatuses
{
    public static string Wire(this ArticleRequestStatus status) =>
        status switch
        {
            ArticleRequestStatus.Queued => "queued",
            ArticleRequestStatus.InProgress => "in_progress",
            ArticleRequestStatus.Fulfilled => "fulfilled",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}

public sealed class ArticleRequest
{
    public required string Id { get; init; }
    public string Topic { get; private set; } = string.Empty;
    public string Query { get; private set; } = string.Empty;
    public string? Context { get; private set; }
    public required string Uid { get; init; }
    public string? Name { get; init; }
    public ArticleRequestStatus Status { get; private set; } = ArticleRequestStatus.Queued;
    public string? ArticleId { get; private set; }
    public string? TriagedByUid { get; private set; }
    public required string CreatedAt { get; init; }
    public string? RedactedAt { get; private set; }

    public static ArticleRequest New(
        string id,
        string topic,
        string query,
        string? context,
        string uid,
        string? name,
        string createdAt) =>
        Rehydrate(id, topic, query, context, uid, name, ArticleRequestStatus.Queued, null, null, createdAt, null);

    public static ArticleRequest Rehydrate(
        string id,
        string topic,
        string query,
        string? context,
        string uid,
        string? name,
        ArticleRequestStatus status,
        string? articleId,
        string? triagedByUid,
        string createdAt,
        string? redactedAt) =>
        new()
        {
            Id = id,
            Topic = topic,
            Query = query,
            Context = context,
            Uid = uid,
            Name = name,
            Status = status,
            ArticleId = articleId,
            TriagedByUid = triagedByUid,
            CreatedAt = createdAt,
            RedactedAt = redactedAt,
        };

    public bool IsReadable() => RedactedAt is null;

    public void Redact(string at)
    {
        Topic = string.Empty;
        Query = string.Empty;
        Context = null;
        RedactedAt = at;
    }

    public void StartTriage(string adminUid, string articleId)
    {
        Status = ArticleRequestStatus.InProgress;
        TriagedByUid = adminUid;
        ArticleId = articleId;
    }

    public void Fulfil(string? adminUid = null)
    {
        if (adminUid is not null)
        {
            TriagedByUid = adminUid;
        }

        Status = ArticleRequestStatus.Fulfilled;
    }
}

public interface IArticleRequestRepository
{
    Task<Result<ArticleRequest, PortError>> Save(ArticleRequest request);
    Task<Result<ArticleRequest?, PortError>> FindById(string id);
    Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForTriage();
    Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForArticle(string articleId);
}
