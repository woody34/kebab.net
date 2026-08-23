using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Memory;

namespace Kebab.Api.Tests;

internal static class BusHarness
{
    public static (LoopbackMessageBus Bus, DataPlugin Plugin) StartMemory()
    {
        var bus = new LoopbackMessageBus();
        var plugin = new DataPlugin(
            bus,
            new DataStores
            {
                Articles = new InMemoryArticleRepository(),
                Reviews = new InMemoryReviewRepository(),
                Verifications = new InMemoryVerificationRepository(),
                Bookmarks = new InMemoryBookmarkRepository(),
                Subscriptions = new InMemorySubscriptionRepository(),
                Feedback = new InMemoryFeedbackRepository(),
                ArticleRequests = new InMemoryArticleRequestRepository(),
                Inbox = new InMemoryNotificationRepository(),
                Profiles = new InMemoryProfileRepository(),
                Helpfulness = new InMemoryHelpfulnessRepository(),
                Prints = new InMemoryPrintAuditRepository(),
            });
        return (bus, plugin);
    }

    public static (LoopbackMessageBus Bus, DataPlugin Plugin) Start(DataStores stores)
    {
        var bus = new LoopbackMessageBus();
        var plugin = new DataPlugin(bus, stores);
        return (bus, plugin);
    }

    public static DataStores FromSql(Kebab.Infrastructure.Sql.SqlStores sql) =>
        new()
        {
            Articles = sql.Articles,
            Reviews = sql.Reviews,
            Verifications = sql.Verifications,
            Bookmarks = sql.Bookmarks,
            Subscriptions = sql.Subscriptions,
            Feedback = sql.Feedback,
            ArticleRequests = sql.ArticleRequests,
            Inbox = sql.Inbox,
            Profiles = sql.Profiles,
            Helpfulness = sql.Helpfulness,
            Prints = sql.Prints,
        };
}
