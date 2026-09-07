using Kebab.Domain;

namespace Kebab.Application;

public sealed class RecordService(
    IBookmarkRepository bookmarks,
    ISubscriptionRepository subscriptions,
    IFeedbackRepository feedback,
    IArticleRequestRepository requests,
    INotificationRepository inbox,
    IProfileRepository profiles,
    IHelpfulnessRepository helpfulness,
    IPrintAuditRepository prints)
{
    public IBookmarkRepository Bookmarks => bookmarks;
    public ISubscriptionRepository Subscriptions => subscriptions;
    public IFeedbackRepository Feedback => feedback;
    public IArticleRequestRepository Requests => requests;
    public INotificationRepository Inbox => inbox;
    public IProfileRepository Profiles => profiles;
    public IHelpfulnessRepository Helpfulness => helpfulness;
    public IPrintAuditRepository Prints => prints;
}
