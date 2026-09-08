using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

/// <summary>Inner store bodies used by loopback data consumers. Never registered as the application ports.</summary>
public sealed class DataStores
{
    public required IArticleRepository Articles { get; init; }
    public required IReviewRepository Reviews { get; init; }
    public required IVerificationRepository Verifications { get; init; }
    public required IBookmarkRepository Bookmarks { get; init; }
    public required ISubscriptionRepository Subscriptions { get; init; }
    public required IFeedbackRepository Feedback { get; init; }
    public required IArticleRequestRepository ArticleRequests { get; init; }
    public required INotificationRepository Inbox { get; init; }
    public required IProfileRepository Profiles { get; init; }
    public required IHelpfulnessRepository Helpfulness { get; init; }
    public required IPrintAuditRepository Prints { get; init; }

    public required ILoginThrottle LoginThrottle { get; init; }

    public required ISessionRegistry Sessions { get; init; }

    public required IAppearanceRepository Appearance { get; init; }
}
