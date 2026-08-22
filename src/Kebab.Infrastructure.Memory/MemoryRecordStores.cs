using Kebab.Domain;

namespace Kebab.Infrastructure.Memory;

public sealed class InMemoryBookmarkRepository : IBookmarkRepository
{
    private readonly Store<Bookmark> _store = new(bookmark => bookmark.Id);

    public Task<Result<Bookmark, PortError>> Save(Bookmark bookmark) => _store.Upsert(bookmark);

    public Task<Result<Bookmark?, PortError>> Find(string uid, string slug) =>
        _store.Find(Bookmark.ComposeId(uid, slug));

    public Task<Result<IReadOnlyList<Bookmark>, PortError>> ListSaved(string uid) =>
        _store.List(bookmark => bookmark.Uid == uid && bookmark.IsLive(), bookmark => bookmark.CreatedAt, descending: true);
}

public sealed class InMemorySubscriptionRepository : ISubscriptionRepository
{
    private readonly Store<CategorySubscription> _store = new(subscription => subscription.Id);

    public Task<Result<CategorySubscription, PortError>> Save(CategorySubscription subscription) =>
        _store.Upsert(subscription);

    public Task<Result<CategorySubscription?, PortError>> Find(string uid, string category) =>
        _store.Find(CategorySubscription.ComposeId(uid, category));

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowed(string uid) =>
        _store.List(subscription => subscription.Uid == uid && subscription.IsLive(), subscription => subscription.CreatedAt, true);

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowers(string category) =>
        _store.List(subscription => subscription.Category == category && subscription.IsLive(), subscription => subscription.CreatedAt, true);
}

public sealed class InMemoryFeedbackRepository : IFeedbackRepository
{
    private readonly Store<ArticleFeedback> _store = new(feedback => feedback.Id);

    public Task<Result<ArticleFeedback, PortError>> Save(ArticleFeedback feedback) => _store.Upsert(feedback);

    public Task<Result<ArticleFeedback?, PortError>> FindById(string id) => _store.Find(id);

    public Task<Result<IReadOnlyList<ArticleFeedback>, PortError>> ListForTriage() =>
        _store.List(_ => true, feedback => feedback.CreatedAt, true);
}

public sealed class InMemoryArticleRequestRepository : IArticleRequestRepository
{
    private readonly Store<ArticleRequest> _store = new(request => request.Id);

    public Task<Result<ArticleRequest, PortError>> Save(ArticleRequest request) => _store.Upsert(request);

    public Task<Result<ArticleRequest?, PortError>> FindById(string id) => _store.Find(id);

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForTriage() =>
        _store.List(_ => true, request => request.CreatedAt, true);

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForArticle(string articleId) =>
        _store.List(request => request.ArticleId == articleId, request => request.CreatedAt, true);
}

public sealed class InMemoryNotificationRepository : INotificationRepository
{
    private readonly Store<InboxNotification> _store = new(notification => notification.Id);

    public Task<Result<InboxNotification, PortError>> Save(InboxNotification notification) =>
        _store.Upsert(notification);

    public Task<Result<InboxNotification?, PortError>> FindById(string id) => _store.Find(id);

    public Task<Result<IReadOnlyList<InboxNotification>, PortError>> ListInbox(string recipientUid) =>
        _store.List(
            notification => notification.RecipientUid == recipientUid && notification.RedactedAt is null,
            notification => notification.CreatedAt,
            true);
}

public sealed class InMemoryProfileRepository : IProfileRepository
{
    private readonly Store<UserProfile> _store = new(profile => profile.Uid);

    public Task<Result<UserProfile, PortError>> Save(UserProfile profile) => _store.Upsert(profile);

    public Task<Result<UserProfile?, PortError>> FindByUid(string uid)
    {
        var found = _store.Find(uid).Result;
        if (!found.IsOk)
        {
            return Task.FromResult(found);
        }

        var profile = found.Value;
        if (profile is { RedactedAt: not null })
        {
            return Task.FromResult(Result<UserProfile?, PortError>.Ok(null));
        }

        return Task.FromResult(Result<UserProfile?, PortError>.Ok(profile));
    }
}

public sealed class InMemoryHelpfulnessRepository : IHelpfulnessRepository
{
    private readonly List<HelpfulnessVote> _votes = [];
    private readonly object _gate = new();

    public Task<Result<HelpfulnessVote, PortError>> Record(HelpfulnessVote vote)
    {
        lock (_gate)
        {
            _votes.Add(vote);
            return Task.FromResult(Result<HelpfulnessVote, PortError>.Ok(vote));
        }
    }

    public Task<Result<IReadOnlyList<HelpfulnessVote>, PortError>> ListForArticle(string slug)
    {
        lock (_gate)
        {
            var votes = _votes
                .Where(vote => vote.Slug == slug)
                .OrderByDescending(vote => vote.CreatedAt)
                .ToList();
            return Task.FromResult(Result<IReadOnlyList<HelpfulnessVote>, PortError>.Ok(votes));
        }
    }
}

public sealed class InMemoryPrintAuditRepository : IPrintAuditRepository
{
    private readonly List<PrintAudit> _entries = [];
    private readonly object _gate = new();

    public Task<Result<PrintAudit, PortError>> Record(PrintAudit entry)
    {
        lock (_gate)
        {
            _entries.Add(entry);
            return Task.FromResult(Result<PrintAudit, PortError>.Ok(entry));
        }
    }

    public Task<Result<IReadOnlyList<PrintAudit>, PortError>> ListForArticle(string articleId)
    {
        lock (_gate)
        {
            var entries = _entries
                .Where(entry => entry.ArticleId == articleId)
                .OrderByDescending(entry => entry.PrintedAt)
                .ToList();
            return Task.FromResult(Result<IReadOnlyList<PrintAudit>, PortError>.Ok(entries));
        }
    }
}

internal sealed class Store<T>
{
    private readonly object _gate = new();
    private readonly Dictionary<string, T> _items = [];
    private readonly Func<T, string> _id;

    public Store(Func<T, string> id) => _id = id;

    public Task<Result<T, PortError>> Upsert(T item)
    {
        lock (_gate)
        {
            _items[_id(item)] = item;
            return Task.FromResult(Result<T, PortError>.Ok(item));
        }
    }

    public Task<Result<T?, PortError>> Find(string id)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<T?, PortError>.Ok(_items.TryGetValue(id, out var item) ? item : default));
        }
    }

    public Task<Result<IReadOnlyList<T>, PortError>> List(
        Func<T, bool> predicate,
        Func<T, string> order,
        bool descending)
    {
        lock (_gate)
        {
            IEnumerable<T> query = _items.Values.Where(predicate);
            query = descending
                ? query.OrderByDescending(order, StringComparer.Ordinal)
                : query.OrderBy(order, StringComparer.Ordinal);
            return Task.FromResult(Result<IReadOnlyList<T>, PortError>.Ok(query.ToList()));
        }
    }
}
