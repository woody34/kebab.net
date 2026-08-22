namespace Kebab.Domain;

public sealed class Bookmark
{
    public required string Id { get; init; }
    public required string Uid { get; init; }
    public required string Slug { get; init; }
    public required string CreatedAt { get; init; }
    public string? RedactedAt { get; private set; }

    public static string ComposeId(string uid, string slug) => $"{uid}:{slug}";

    public static Bookmark Place(string uid, string slug, string at) =>
        Rehydrate(ComposeId(uid, slug), uid, slug, at, null);

    public static Bookmark Rehydrate(string id, string uid, string slug, string createdAt, string? redactedAt) =>
        new()
        {
            Id = id,
            Uid = uid,
            Slug = slug,
            CreatedAt = createdAt,
            RedactedAt = redactedAt,
        };

    public bool IsLive() => RedactedAt is null;

    public void Redact(string at) => RedactedAt = at;
}

public interface IBookmarkRepository
{
    Task<Result<Bookmark, PortError>> Save(Bookmark bookmark);
    Task<Result<Bookmark?, PortError>> Find(string uid, string slug);
    Task<Result<IReadOnlyList<Bookmark>, PortError>> ListSaved(string uid);
}

public sealed class CategorySubscription
{
    public required string Id { get; init; }
    public required string Uid { get; init; }
    public required string Category { get; init; }
    public required string CreatedAt { get; init; }
    public string? RedactedAt { get; private set; }

    public static string ComposeId(string uid, string category) => $"{uid}:{category}";

    public static CategorySubscription Follow(string uid, string category, string at) =>
        Rehydrate(ComposeId(uid, category), uid, category, at, null);

    public static CategorySubscription Rehydrate(
        string id,
        string uid,
        string category,
        string createdAt,
        string? redactedAt) =>
        new()
        {
            Id = id,
            Uid = uid,
            Category = category,
            CreatedAt = createdAt,
            RedactedAt = redactedAt,
        };

    public bool IsLive() => RedactedAt is null;

    public void Redact(string at) => RedactedAt = at;
}

public interface ISubscriptionRepository
{
    Task<Result<CategorySubscription, PortError>> Save(CategorySubscription subscription);
    Task<Result<CategorySubscription?, PortError>> Find(string uid, string category);
    Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowed(string uid);
    Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowers(string category);
}
