using Microsoft.Extensions.Hosting;
using MongoDB.Driver;

namespace Kebab.Infrastructure.Mongo;

/// <summary>
/// All index DDL in one place, run once at startup instead of synchronously in
/// repository constructors. Covers the unique article slug plus every field the
/// record stores filter on.
/// </summary>
public static class MongoIndexes
{
    public static async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken = default)
    {
        await database.GetCollection<ArticleDocument>("articles").Indexes.CreateOneAsync(
            new CreateIndexModel<ArticleDocument>(
                Builders<ArticleDocument>.IndexKeys.Ascending(document => document.Slug),
                new CreateIndexOptions { Unique = true }),
            cancellationToken: cancellationToken);

        await Ascending<ReviewDocument>(database, "reviews", document => document.ArticleId, cancellationToken);
        await Ascending<BookmarkDocument>(database, "bookmarks", document => document.Uid, cancellationToken);
        await Ascending<SubscriptionDocument>(database, "subscriptions", document => document.Uid, cancellationToken);
        await Ascending<SubscriptionDocument>(database, "subscriptions", document => document.Category, cancellationToken);
        await Ascending<ArticleRequestDocument>(database, "articleRequests", document => document.ArticleId, cancellationToken);
        await Ascending<InboxDocument>(database, "inbox", document => document.RecipientUid, cancellationToken);
        await Ascending<HelpfulnessDocument>(database, "helpfulness", document => document.Slug, cancellationToken);
        await Ascending<PrintAuditDocument>(database, "printAudits", document => document.ArticleId, cancellationToken);

        // verifications are keyed by slug (_id) and profiles by uid (_id); the
        // primary key already covers their lookups.
    }

    private static Task Ascending<TDocument>(
        IMongoDatabase database,
        string collection,
        System.Linq.Expressions.Expression<Func<TDocument, object?>> field,
        CancellationToken cancellationToken) =>
        database.GetCollection<TDocument>(collection).Indexes.CreateOneAsync(
            new CreateIndexModel<TDocument>(Builders<TDocument>.IndexKeys.Ascending(field)),
            cancellationToken: cancellationToken);
}

/// <summary>Runs the index DDL once, asynchronously, when the host starts.</summary>
public sealed class MongoIndexInitializer(IMongoDatabase database) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        MongoIndexes.EnsureAsync(database, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
