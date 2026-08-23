using System.Linq.Expressions;
using Kebab.Domain;
using MongoDB.Driver;

namespace Kebab.Infrastructure.Mongo;

public sealed class MongoBookmarkRepository(IMongoDatabase database) : IBookmarkRepository
{
    private readonly IMongoCollection<BookmarkDocument> _collection =
        database.GetCollection<BookmarkDocument>("bookmarks");

    public Task<Result<Bookmark, PortError>> Save(Bookmark bookmark) =>
        MongoQueries.Replace(_collection, candidate => candidate.Id == bookmark.Id, BookmarkDocument.From(bookmark), document => document.ToRecord());

    public Task<Result<Bookmark?, PortError>> Find(string uid, string slug) =>
        MongoQueries.One(_collection, candidate => candidate.Id == Bookmark.ComposeId(uid, slug), document => document.ToRecord());

    public Task<Result<IReadOnlyList<Bookmark>, PortError>> ListSaved(string uid) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.Uid == uid && candidate.RedactedAt == null,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());
}

public sealed class MongoSubscriptionRepository(IMongoDatabase database) : ISubscriptionRepository
{
    private readonly IMongoCollection<SubscriptionDocument> _collection =
        database.GetCollection<SubscriptionDocument>("subscriptions");

    public Task<Result<CategorySubscription, PortError>> Save(CategorySubscription subscription) =>
        MongoQueries.Replace(
            _collection,
            candidate => candidate.Id == subscription.Id,
            SubscriptionDocument.From(subscription),
            document => document.ToRecord());

    public Task<Result<CategorySubscription?, PortError>> Find(string uid, string category) =>
        MongoQueries.One(
            _collection,
            candidate => candidate.Id == CategorySubscription.ComposeId(uid, category),
            document => document.ToRecord());

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowed(string uid) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.Uid == uid && candidate.RedactedAt == null,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowers(string category) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.Category == category && candidate.RedactedAt == null,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());
}

public sealed class MongoFeedbackRepository(IMongoDatabase database) : IFeedbackRepository
{
    private readonly IMongoCollection<FeedbackDocument> _collection =
        database.GetCollection<FeedbackDocument>("feedback");

    public Task<Result<ArticleFeedback, PortError>> Save(ArticleFeedback feedback) =>
        MongoQueries.Replace(_collection, candidate => candidate.Id == feedback.Id, FeedbackDocument.From(feedback), document => document.ToRecord());

    public Task<Result<ArticleFeedback?, PortError>> FindById(string id) =>
        MongoQueries.One(_collection, candidate => candidate.Id == id, document => document.ToRecord());

    public Task<Result<IReadOnlyList<ArticleFeedback>, PortError>> ListForTriage() =>
        MongoQueries.Many(_collection, _ => true, candidate => candidate.CreatedAt, document => document.ToRecord());
}

public sealed class MongoArticleRequestRepository(IMongoDatabase database) : IArticleRequestRepository
{
    private readonly IMongoCollection<ArticleRequestDocument> _collection =
        database.GetCollection<ArticleRequestDocument>("articleRequests");

    public Task<Result<ArticleRequest, PortError>> Save(ArticleRequest request) =>
        MongoQueries.Replace(_collection, candidate => candidate.Id == request.Id, ArticleRequestDocument.From(request), document => document.ToRecord());

    public Task<Result<ArticleRequest?, PortError>> FindById(string id) =>
        MongoQueries.One(_collection, candidate => candidate.Id == id, document => document.ToRecord());

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForTriage() =>
        MongoQueries.Many(_collection, _ => true, candidate => candidate.CreatedAt, document => document.ToRecord());

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForArticle(string articleId) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.ArticleId == articleId,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());
}

public sealed class MongoNotificationRepository(IMongoDatabase database) : INotificationRepository
{
    private readonly IMongoCollection<InboxDocument> _collection = database.GetCollection<InboxDocument>("inbox");

    public Task<Result<InboxNotification, PortError>> Save(InboxNotification notification) =>
        MongoQueries.Replace(
            _collection,
            candidate => candidate.Id == notification.Id,
            InboxDocument.From(notification),
            document => document.ToRecord());

    public Task<Result<InboxNotification?, PortError>> FindById(string id) =>
        MongoQueries.One(_collection, candidate => candidate.Id == id, document => document.ToRecord());

    public Task<Result<IReadOnlyList<InboxNotification>, PortError>> ListInbox(string recipientUid) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.RecipientUid == recipientUid && candidate.RedactedAt == null,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());
}

public sealed class MongoProfileRepository(IMongoDatabase database) : IProfileRepository
{
    private readonly IMongoCollection<ProfileDocument> _collection =
        database.GetCollection<ProfileDocument>("profiles");

    public Task<Result<UserProfile, PortError>> Save(UserProfile profile) =>
        MongoQueries.Replace(_collection, candidate => candidate.Uid == profile.Uid, ProfileDocument.From(profile), document => document.ToRecord());

    public async Task<Result<UserProfile?, PortError>> FindByUid(string uid)
    {
        var found = await MongoQueries.One(_collection, candidate => candidate.Uid == uid, document => document.ToRecord());
        if (!found.IsOk)
        {
            return found;
        }

        return Result<UserProfile?, PortError>.Ok(found.Value is { RedactedAt: null } ? found.Value : null);
    }
}

public sealed class MongoHelpfulnessRepository(IMongoDatabase database) : IHelpfulnessRepository
{
    private readonly IMongoCollection<HelpfulnessDocument> _collection =
        database.GetCollection<HelpfulnessDocument>("helpfulness");

    public async Task<Result<HelpfulnessVote, PortError>> Record(HelpfulnessVote vote)
    {
        try
        {
            await _collection.InsertOneAsync(HelpfulnessDocument.From(vote));
            return Result<HelpfulnessVote, PortError>.Ok(vote);
        }
        catch (Exception error)
        {
            return Result<HelpfulnessVote, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public Task<Result<IReadOnlyList<HelpfulnessVote>, PortError>> ListForSlug(string slug) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.Slug == slug,
            candidate => candidate.CreatedAt,
            document => document.ToRecord());
}

public sealed class MongoPrintAuditRepository(IMongoDatabase database) : IPrintAuditRepository
{
    private readonly IMongoCollection<PrintAuditDocument> _collection =
        database.GetCollection<PrintAuditDocument>("printAudits");

    public async Task<Result<PrintAudit, PortError>> Record(PrintAudit entry)
    {
        try
        {
            await _collection.InsertOneAsync(PrintAuditDocument.From(entry));
            return Result<PrintAudit, PortError>.Ok(entry);
        }
        catch (Exception error)
        {
            return Result<PrintAudit, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public Task<Result<IReadOnlyList<PrintAudit>, PortError>> ListForArticle(string articleId) =>
        MongoQueries.Many(
            _collection,
            candidate => candidate.ArticleId == articleId,
            candidate => candidate.PrintedAt,
            document => document.ToRecord());
}

internal static class MongoQueries
{
    public static async Task<Result<TRecord, PortError>> Replace<TDocument, TRecord>(
        IMongoCollection<TDocument> collection,
        Expression<Func<TDocument, bool>> filter,
        TDocument document,
        Func<TDocument, TRecord> map)
    {
        try
        {
            await collection.ReplaceOneAsync(filter, document, new ReplaceOptions { IsUpsert = true });
            return Result<TRecord, PortError>.Ok(map(document));
        }
        catch (Exception error)
        {
            return Result<TRecord, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public static async Task<Result<TRecord?, PortError>> One<TDocument, TRecord>(
        IMongoCollection<TDocument> collection,
        Expression<Func<TDocument, bool>> filter,
        Func<TDocument, TRecord> map)
        where TRecord : class
    {
        try
        {
            var document = await collection.Find(filter).FirstOrDefaultAsync();
            return Result<TRecord?, PortError>.Ok(document is null ? null : map(document));
        }
        catch (Exception error)
        {
            return Result<TRecord?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    /// <summary>
    /// Lists newest-first with the sort pushed to the server. The sort fields
    /// are ISO-8601 UTC strings, so Mongo's binary string ordering matches the
    /// ordinal ordering the in-memory store uses.
    /// </summary>
    public static async Task<Result<IReadOnlyList<TRecord>, PortError>> Many<TDocument, TRecord>(
        IMongoCollection<TDocument> collection,
        Expression<Func<TDocument, bool>> filter,
        Expression<Func<TDocument, object>> order,
        Func<TDocument, TRecord> map)
    {
        try
        {
            var documents = await collection.Find(filter).SortByDescending(order).ToListAsync();
            return Result<IReadOnlyList<TRecord>, PortError>.Ok(documents.Select(map).ToList());
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<TRecord>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}


public sealed class MongoAppearanceRepository(IMongoDatabase database) : IAppearanceRepository
{
    private readonly IMongoCollection<AppearanceDocument> _collection =
        database.GetCollection<AppearanceDocument>("appearance");

    public async Task<Result<SiteAppearance, PortError>> Load()
    {
        var found = await MongoQueries.One(_collection, candidate => candidate.Id == "site", document => document);
        if (!found.IsOk)
        {
            return Result<SiteAppearance, PortError>.Err(found.Error!);
        }

        if (found.Value is null || string.IsNullOrWhiteSpace(found.Value.Json))
        {
            return Result<SiteAppearance, PortError>.Ok(SiteAppearance.Empty);
        }

        try
        {
            var parsed = System.Text.Json.JsonSerializer.Deserialize<SiteAppearance>(found.Value.Json)
                ?? SiteAppearance.Empty;
            return Result<SiteAppearance, PortError>.Ok(parsed);
        }
        catch (Exception error)
        {
            return Result<SiteAppearance, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance)
    {
        var document = new AppearanceDocument
        {
            Id = "site",
            Json = System.Text.Json.JsonSerializer.Serialize(appearance),
        };
        var saved = await MongoQueries.Replace(
            _collection,
            candidate => candidate.Id == "site",
            document,
            stored => stored);
        if (!saved.IsOk)
        {
            return Result<SiteAppearance, PortError>.Err(saved.Error!);
        }

        return Result<SiteAppearance, PortError>.Ok(appearance);
    }
}
