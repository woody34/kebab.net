namespace Kebab.Domain;

public enum NotificationKind
{
    ReviewAssigned,
    NewCommit,
    VerdictSubmitted,
    ReleasePublished,
    ArticleRequestFulfilled,
}

public static class NotificationKinds
{
    public static string Wire(this NotificationKind kind) =>
        kind switch
        {
            NotificationKind.ReviewAssigned => "ReviewAssigned",
            NotificationKind.NewCommit => "NewCommit",
            NotificationKind.VerdictSubmitted => "VerdictSubmitted",
            NotificationKind.ReleasePublished => "ReleasePublished",
            NotificationKind.ArticleRequestFulfilled => "ArticleRequestFulfilled",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}

public sealed class InboxNotification
{
    public required string Id { get; init; }
    public required string RecipientUid { get; init; }
    public required NotificationKind Kind { get; init; }
    public required string ArticleId { get; init; }
    public required string Slug { get; init; }
    public required string ArticleTitle { get; init; }
    public string? ReviewId { get; init; }
    public string? RevisionId { get; init; }
    public string? ActorUid { get; init; }
    public string? ActorName { get; init; }
    public string Summary { get; private set; } = string.Empty;
    public string? ReadAt { get; private set; }
    public required string CreatedAt { get; init; }
    public string? RedactedAt { get; private set; }

    public static InboxNotification New(
        string id,
        string recipientUid,
        NotificationKind kind,
        string articleId,
        string slug,
        string articleTitle,
        string summary,
        string createdAt,
        string? reviewId = null,
        string? revisionId = null,
        string? actorUid = null,
        string? actorName = null) =>
        Rehydrate(
            id,
            recipientUid,
            kind,
            articleId,
            slug,
            articleTitle,
            reviewId,
            revisionId,
            actorUid,
            actorName,
            summary,
            null,
            createdAt,
            null);

    public static InboxNotification Rehydrate(
        string id,
        string recipientUid,
        NotificationKind kind,
        string articleId,
        string slug,
        string articleTitle,
        string? reviewId,
        string? revisionId,
        string? actorUid,
        string? actorName,
        string summary,
        string? readAt,
        string createdAt,
        string? redactedAt) =>
        new()
        {
            Id = id,
            RecipientUid = recipientUid,
            Kind = kind,
            ArticleId = articleId,
            Slug = slug,
            ArticleTitle = articleTitle,
            ReviewId = reviewId,
            RevisionId = revisionId,
            ActorUid = actorUid,
            ActorName = actorName,
            Summary = summary,
            ReadAt = readAt,
            CreatedAt = createdAt,
            RedactedAt = redactedAt,
        };

    public bool IsUnread() => ReadAt is null;

    public void MarkRead(string at)
    {
        if (ReadAt is null)
        {
            ReadAt = at;
        }
    }

    public void Redact(string at)
    {
        Summary = string.Empty;
        RedactedAt = at;
    }
}

public interface INotificationRepository
{
    Task<Result<InboxNotification, PortError>> Save(InboxNotification notification);
    Task<Result<InboxNotification?, PortError>> FindById(string id);
    Task<Result<IReadOnlyList<InboxNotification>, PortError>> ListInbox(string recipientUid);

    /// <summary>
    /// Mark every unread notification for one recipient read, and answer how
    /// many moved. The default reads the inbox and writes each unread row back
    /// whole, which is one round trip per notification; a store that can
    /// express a conditional bulk update does it in a single write.
    /// </summary>
    async Task<Result<int, PortError>> MarkAllRead(string recipientUid, string at)
    {
        var listed = await ListInbox(recipientUid);
        if (!listed.IsOk)
        {
            return Result<int, PortError>.Err(listed.Error!);
        }

        var read = 0;
        foreach (var item in listed.Value!.Where(item => item.IsUnread()))
        {
            item.MarkRead(at);
            var saved = await Save(item);
            if (!saved.IsOk)
            {
                return Result<int, PortError>.Err(saved.Error!);
            }

            read += 1;
        }

        return Result<int, PortError>.Ok(read);
    }
}

public sealed class UserProfile
{
    public required string Uid { get; init; }
    public required string DisplayName { get; set; }
    public string? Title { get; set; }
    public string? Credentials { get; set; }
    public string? Bio { get; set; }
    public string? PhotoKey { get; set; }
    public bool DisplayConsent { get; set; }
    public string? RedactedAt { get; private set; }

    public static UserProfile New(string uid, string displayName) =>
        Rehydrate(uid, displayName, null, null, null, null, false, null);

    public static UserProfile Rehydrate(
        string uid,
        string displayName,
        string? title,
        string? credentials,
        string? bio,
        string? photoKey,
        bool displayConsent,
        string? redactedAt) =>
        new()
        {
            Uid = uid,
            DisplayName = displayName,
            Title = title,
            Credentials = credentials,
            Bio = bio,
            PhotoKey = photoKey,
            DisplayConsent = displayConsent,
            RedactedAt = redactedAt,
        };

    public bool MayAppearOnByline() => DisplayConsent && RedactedAt is null;

    public void Redact(string at)
    {
        DisplayName = string.Empty;
        Title = null;
        Credentials = null;
        Bio = null;
        PhotoKey = null;
        DisplayConsent = false;
        RedactedAt = at;
    }
}

public interface IProfileRepository
{
    Task<Result<UserProfile, PortError>> Save(UserProfile profile);
    Task<Result<UserProfile?, PortError>> FindByUid(string uid);
}
