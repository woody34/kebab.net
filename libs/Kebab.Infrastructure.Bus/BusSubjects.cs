namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Request-reply subjects for structured CRUD and the JetStream-shaped event
/// subjects. Dots in an aggregate id are escaped to <c>~</c> so a slug cannot
/// fork the subject tree.
/// </summary>
public static class BusSubjects
{
    public const string ArticlesFindBySlug = "kebab.data.articles.findBySlug";
    public const string ArticlesFindById = "kebab.data.articles.findById";
    public const string ArticlesCreate = "kebab.data.articles.create";
    public const string ArticlesSave = "kebab.data.articles.save";
    public const string ArticlesPatch = "kebab.data.articles.patch";
    public const string ArticlesFindPublished = "kebab.data.articles.findPublished";
    public const string ArticlesFindByRevisionStatus = "kebab.data.articles.findByRevisionStatus";

    public const string ReviewsFindOpenByArticle = "kebab.data.reviews.findOpenByArticle";
    public const string ReviewsFindByArticleId = "kebab.data.reviews.findByArticleId";
    public const string ReviewsSave = "kebab.data.reviews.save";
    public const string ReviewsPatch = "kebab.data.reviews.patch";
    public const string ReviewsListByArticle = "kebab.data.reviews.listByArticle";

    public const string VerificationsRecord = "kebab.data.verifications.record";
    public const string VerificationsFindBySlug = "kebab.data.verifications.findBySlug";
    public const string VerificationsFindBySlugs = "kebab.data.verifications.findBySlugs";

    public const string BookmarksSave = "kebab.data.bookmarks.save";
    public const string BookmarksFind = "kebab.data.bookmarks.find";
    public const string BookmarksListSaved = "kebab.data.bookmarks.listSaved";

    public const string SubscriptionsSave = "kebab.data.subscriptions.save";
    public const string SubscriptionsFind = "kebab.data.subscriptions.find";
    public const string SubscriptionsListFollowed = "kebab.data.subscriptions.listFollowed";
    public const string SubscriptionsListFollowers = "kebab.data.subscriptions.listFollowers";

    public const string FeedbackSave = "kebab.data.feedback.save";
    public const string FeedbackFindById = "kebab.data.feedback.findById";
    public const string FeedbackListForTriage = "kebab.data.feedback.listForTriage";

    public const string ArticleRequestsSave = "kebab.data.articleRequests.save";
    public const string ArticleRequestsFindById = "kebab.data.articleRequests.findById";
    public const string ArticleRequestsListForTriage = "kebab.data.articleRequests.listForTriage";
    public const string ArticleRequestsListForArticle = "kebab.data.articleRequests.listForArticle";

    public const string InboxSave = "kebab.data.inbox.save";
    public const string InboxFindById = "kebab.data.inbox.findById";
    public const string InboxListInbox = "kebab.data.inbox.listInbox";
    public const string InboxMarkAllRead = "kebab.data.inbox.markAllRead";

    public const string ProfilesSave = "kebab.data.profiles.save";
    public const string ProfilesFindByUid = "kebab.data.profiles.findByUid";

    public const string HelpfulnessRecord = "kebab.data.helpfulness.record";
    public const string HelpfulnessListForSlug = "kebab.data.helpfulness.listForSlug";

    public const string PrintsRecord = "kebab.data.prints.record";
    public const string PrintsListForArticle = "kebab.data.prints.listForArticle";

    public const string SessionsOpen = "kebab.data.sessions.open";
    public const string SessionsFind = "kebab.data.sessions.find";
    public const string SessionsRevoke = "kebab.data.sessions.revoke";
    public const string SessionsRevokeAll = "kebab.data.sessions.revokeAll";

    public const string AuthAccount = "kebab.auth.account";

    public const string LoginThrottleRefusedUntil = "kebab.data.loginThrottle.refusedUntil";
    public const string LoginThrottleFail = "kebab.data.loginThrottle.fail";
    public const string LoginThrottleSucceed = "kebab.data.loginThrottle.succeed";

    public const string AppearanceLoad = "kebab.data.appearance.load";
    public const string AppearanceSave = "kebab.data.appearance.save";

    public const string ObjectsPut = "kebab.objects.put";
    public const string ObjectsGet = "kebab.objects.get";

    public const string AuthSignIn = "kebab.auth.signIn";
    public const string AuthVerify = "kebab.auth.verify";

    public const string DataQueue = "kebab-data";
    public const string ObjectsQueue = "kebab-objects";
    public const string AuthQueue = "kebab-auth";

    public const string EventsPrefix = "kebab.events.";

    public static string QueueGroup(string subject)
    {
        if (subject.StartsWith("kebab.objects.", StringComparison.Ordinal))
        {
            return ObjectsQueue;
        }

        if (subject.StartsWith("kebab.auth.", StringComparison.Ordinal))
        {
            return AuthQueue;
        }

        return DataQueue;
    }

    public static string Event(string aggregateType, string aggregateId) =>
        $"{EventsPrefix}{aggregateType}.{Escape(aggregateId)}";

    public static string Escape(string value) => value.Replace(".", "~", StringComparison.Ordinal);
}
