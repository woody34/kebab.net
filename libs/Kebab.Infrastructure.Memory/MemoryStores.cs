using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Memory;

/// <summary>In-memory data stores for the loopback bus consumer.</summary>
public static class MemoryStores
{
    public static DataStores Create() => new()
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
        LoginThrottle = new LocalLoginThrottle(),
        Sessions = new LocalSessionRegistry(),
        Appearance = new InMemoryAppearanceRepository(),
    };
}
