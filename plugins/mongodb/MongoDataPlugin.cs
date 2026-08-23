using Kebab.Infrastructure.Bus;
using MongoDB.Driver;

namespace Kebab.Infrastructure.Mongo;

/// <summary>In-process MongoDB data plugin. Loaded by id <c>mongodb</c>, never named by the host.</summary>
public sealed class MongoDataPlugin : IDataPlugin
{
    public string Id => "mongodb";

    public DataPluginBinding Create(PluginContext context)
    {
        var url = context.Get("KEBAB_MONGO_URL") ?? "mongodb://localhost:27017";
        var databaseName = context.Get("KEBAB_MONGO_DATABASE") ?? "kebab";
        var database = new MongoClient(url).GetDatabase(databaseName);
        return new DataPluginBinding
        {
            Stores = new DataStores
            {
                Articles = new MongoArticleRepository(database),
                Reviews = new MongoReviewRepository(database),
                Verifications = new MongoVerificationRepository(database),
                Bookmarks = new MongoBookmarkRepository(database),
                Subscriptions = new MongoSubscriptionRepository(database),
                Feedback = new MongoFeedbackRepository(database),
                ArticleRequests = new MongoArticleRequestRepository(database),
                Inbox = new MongoNotificationRepository(database),
                Profiles = new MongoProfileRepository(database),
                Helpfulness = new MongoHelpfulnessRepository(database),
                Prints = new MongoPrintAuditRepository(database),
                Appearance = new MongoAppearanceRepository(database),
            },
            Startup = new MongoIndexInitializer(database),
        };
    }
}
