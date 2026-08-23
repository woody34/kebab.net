using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Memory;

/// <summary>In-process memory data plugin. The default when no plugin spec is set.</summary>
public sealed class MemoryDataPlugin : IDataPlugin
{
    public string Id => "memory";

    public DataPluginBinding Create(PluginContext context) =>
        new()
        {
            Stores = new DataStores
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
                Appearance = new InMemoryAppearanceRepository(),
            },
        };
}
