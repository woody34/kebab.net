namespace Kebab.Domain;

/// <summary>
/// Lifecycle status carried by an article revision.
/// Status lives on the revision; the article's published pointer names what a reader sees.
/// </summary>
public enum ArticleStatus
{
    InReview,
    Approved,
    Published,
    Rejected,
    Archived,
    Superseded,
}

public static class ArticleStatuses
{
    public static readonly ArticleStatus[] All =
    [
        ArticleStatus.InReview,
        ArticleStatus.Approved,
        ArticleStatus.Published,
        ArticleStatus.Rejected,
        ArticleStatus.Archived,
        ArticleStatus.Superseded,
    ];

    public static IReadOnlyList<ArticleStatus> AllowedNext(this ArticleStatus status) =>
        status switch
        {
            ArticleStatus.InReview =>
            [
                ArticleStatus.Approved,
                ArticleStatus.Rejected,
                ArticleStatus.Archived,
                ArticleStatus.Superseded,
            ],
            ArticleStatus.Approved =>
            [
                ArticleStatus.Published,
                ArticleStatus.InReview,
                ArticleStatus.Archived,
                ArticleStatus.Superseded,
            ],
            ArticleStatus.Published => [ArticleStatus.Archived],
            ArticleStatus.Rejected =>
            [
                ArticleStatus.InReview,
                ArticleStatus.Archived,
                ArticleStatus.Superseded,
            ],
            ArticleStatus.Archived => [],
            ArticleStatus.Superseded => [],
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static bool MayMoveTo(this ArticleStatus from, ArticleStatus to) =>
        from.AllowedNext().Contains(to);

    public static ArticleEventType Event(this ArticleStatus status) =>
        status switch
        {
            ArticleStatus.InReview => ArticleEventType.SubmittedForReview,
            ArticleStatus.Approved => ArticleEventType.Approved,
            ArticleStatus.Published => ArticleEventType.Published,
            ArticleStatus.Rejected => ArticleEventType.Rejected,
            ArticleStatus.Archived => ArticleEventType.Archived,
            ArticleStatus.Superseded => ArticleEventType.Superseded,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static string Label(this ArticleStatus status) =>
        status switch
        {
            ArticleStatus.InReview => "In Review",
            ArticleStatus.Approved => "Approved",
            ArticleStatus.Published => "Published",
            ArticleStatus.Rejected => "Rejected",
            ArticleStatus.Archived => "Archived",
            ArticleStatus.Superseded => "Superseded",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}

public enum ArticleEventType
{
    SubmittedForReview,
    Approved,
    Rejected,
    Published,
    Archived,
    Superseded,
}

public static class ArticleEventTypes
{
    public static string Label(this ArticleEventType eventType) =>
        eventType switch
        {
            ArticleEventType.SubmittedForReview => "Submitted For Review",
            ArticleEventType.Approved => "Approved",
            ArticleEventType.Rejected => "Rejected",
            ArticleEventType.Published => "Published",
            ArticleEventType.Archived => "Archived",
            ArticleEventType.Superseded => "Superseded",
            _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, null),
        };
}
