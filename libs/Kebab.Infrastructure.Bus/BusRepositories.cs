using Kebab.Domain;

namespace Kebab.Infrastructure.Bus;

public sealed class BusArticleRepository(IMessageBus bus) : IArticleRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<Article?, PortError>> FindBySlug(string slug) =>
        MapOptional(_client.Ask<ArticleWire?>(BusSubjects.ArticlesFindBySlug, new SlugQuery(slug)));

    public Task<Result<Article?, PortError>> FindById(string id) =>
        MapOptional(_client.Ask<ArticleWire?>(BusSubjects.ArticlesFindById, new IdQuery(id)));

    public Task<Result<Article, PortError>> Create(Article article) =>
        MapRequired(_client.Ask<ArticleWire>(BusSubjects.ArticlesCreate, ArticleWire.From(article)));

    public Task<Result<Article, PortError>> Save(Article article) =>
        MapRequired(_client.Ask<ArticleWire>(BusSubjects.ArticlesSave, ArticleWire.From(article)));

    /// <summary>
    /// Ships the change, not the article, and answers with the caller's own
    /// copy. Reading the record back would put every revision body on the wire
    /// again and give away exactly the saving the patch just made.
    /// </summary>
    public async Task<Result<Article, PortError>> Patch(Article article, ArticlePatch patch)
    {
        var acked = await _client.Ask<WriteAck>(
            BusSubjects.ArticlesPatch,
            ArticlePatchWire.From(article.Id, patch));
        return acked.IsOk
            ? Result<Article, PortError>.Ok(article)
            : Result<Article, PortError>.Err(acked.Error!);
    }

    public Task<Result<IReadOnlyList<Article>, PortError>> FindPublished() =>
        MapArticles(_client.Ask<List<ArticleWire>>(BusSubjects.ArticlesFindPublished, new EmptyQuery()));

    public Task<Result<IReadOnlyList<Article>, PortError>> FindByRevisionStatus(ArticleStatus status) =>
        MapArticles(_client.Ask<List<ArticleWire>>(
            BusSubjects.ArticlesFindByRevisionStatus,
            new StatusQuery(status)));

    private static async Task<Result<Article?, PortError>> MapOptional(Task<Result<ArticleWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Article?, PortError>.Ok(result.Value?.ToArticle())
            : Result<Article?, PortError>.Err(result.Error!);
    }

    private static async Task<Result<Article, PortError>> MapRequired(Task<Result<ArticleWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Article, PortError>.Ok(result.Value!.ToArticle())
            : Result<Article, PortError>.Err(result.Error!);
    }

    private static async Task<Result<IReadOnlyList<Article>, PortError>> MapArticles(
        Task<Result<List<ArticleWire>, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<IReadOnlyList<Article>, PortError>.Ok(result.Value!.Select(wire => wire.ToArticle()).ToList())
            : Result<IReadOnlyList<Article>, PortError>.Err(result.Error!);
    }
}

public sealed class BusReviewRepository(IMessageBus bus) : IReviewRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<Review?, PortError>> FindOpenByArticle(Article article) =>
        MapReview(_client.Ask<ReviewWire?>(
            BusSubjects.ReviewsFindOpenByArticle,
            ArticleWire.From(article)));

    public Task<Result<Review?, PortError>> FindByArticleId(string articleId) =>
        MapReview(_client.Ask<ReviewWire?>(
            BusSubjects.ReviewsFindByArticleId,
            new ArticleIdQuery(articleId)));

    public Task<Result<Review, PortError>> Save(Review review) =>
        MapSaved(_client.Ask<ReviewWire>(BusSubjects.ReviewsSave, ReviewWire.From(review)));

    /// <summary>Ships the change, not the review; see the article repository.</summary>
    public async Task<Result<Review, PortError>> Patch(Review review, ReviewPatch patch)
    {
        var acked = await _client.Ask<WriteAck>(
            BusSubjects.ReviewsPatch,
            ReviewPatchWire.From(review, patch));
        return acked.IsOk
            ? Result<Review, PortError>.Ok(review)
            : Result<Review, PortError>.Err(acked.Error!);
    }

    public async Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId)
    {
        var result = await _client.Ask<List<ReviewWire>>(
            BusSubjects.ReviewsListByArticle,
            new ArticleIdQuery(articleId));
        return result.IsOk
            ? Result<IReadOnlyList<Review>, PortError>.Ok(result.Value!.Select(wire => wire.ToReview()).ToList())
            : Result<IReadOnlyList<Review>, PortError>.Err(result.Error!);
    }

    private static async Task<Result<Review?, PortError>> MapReview(Task<Result<ReviewWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Review?, PortError>.Ok(result.Value?.ToReview())
            : Result<Review?, PortError>.Err(result.Error!);
    }

    private static async Task<Result<Review, PortError>> MapSaved(Task<Result<ReviewWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Review, PortError>.Ok(result.Value!.ToReview())
            : Result<Review, PortError>.Err(result.Error!);
    }
}

public sealed class BusVerificationRepository(IMessageBus bus) : IVerificationRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry) =>
        _client.Ask<VerificationEntry>(BusSubjects.VerificationsRecord, entry);

    public Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug) =>
        _client.Ask<VerificationEntry?>(BusSubjects.VerificationsFindBySlug, new SlugQuery(slug));

    public async Task<Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>> FindBySlugs(
        IReadOnlyCollection<string> slugs)
    {
        var result = await _client.Ask<Dictionary<string, VerificationEntry>>(
            BusSubjects.VerificationsFindBySlugs,
            new SlugsQuery([.. slugs]));
        return result.IsOk
            ? Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>.Ok(result.Value!)
            : Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>.Err(result.Error!);
    }
}

public sealed class BusBookmarkRepository(IMessageBus bus) : IBookmarkRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<Bookmark, PortError>> Save(Bookmark bookmark) =>
        Map(_client.Ask<BookmarkWire>(BusSubjects.BookmarksSave, BookmarkWire.From(bookmark)));

    public Task<Result<Bookmark?, PortError>> Find(string uid, string slug) =>
        MapOptional(_client.Ask<BookmarkWire?>(BusSubjects.BookmarksFind, new UidSlugQuery(uid, slug)));

    public async Task<Result<IReadOnlyList<Bookmark>, PortError>> ListSaved(string uid)
    {
        var result = await _client.Ask<List<BookmarkWire>>(BusSubjects.BookmarksListSaved, new UidQuery(uid));
        return result.IsOk
            ? Result<IReadOnlyList<Bookmark>, PortError>.Ok(result.Value!.Select(wire => wire.ToBookmark()).ToList())
            : Result<IReadOnlyList<Bookmark>, PortError>.Err(result.Error!);
    }

    private static async Task<Result<Bookmark, PortError>> Map(Task<Result<BookmarkWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Bookmark, PortError>.Ok(result.Value!.ToBookmark())
            : Result<Bookmark, PortError>.Err(result.Error!);
    }

    private static async Task<Result<Bookmark?, PortError>> MapOptional(Task<Result<BookmarkWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<Bookmark?, PortError>.Ok(result.Value?.ToBookmark())
            : Result<Bookmark?, PortError>.Err(result.Error!);
    }
}

public sealed class BusSubscriptionRepository(IMessageBus bus) : ISubscriptionRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<CategorySubscription, PortError>> Save(CategorySubscription subscription) =>
        Map(_client.Ask<SubscriptionWire>(BusSubjects.SubscriptionsSave, SubscriptionWire.From(subscription)));

    public Task<Result<CategorySubscription?, PortError>> Find(string uid, string category) =>
        MapOptional(_client.Ask<SubscriptionWire?>(
            BusSubjects.SubscriptionsFind,
            new UidCategoryQuery(uid, category)));

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowed(string uid) =>
        MapList(_client.Ask<List<SubscriptionWire>>(BusSubjects.SubscriptionsListFollowed, new UidQuery(uid)));

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowers(string category) =>
        MapList(_client.Ask<List<SubscriptionWire>>(
            BusSubjects.SubscriptionsListFollowers,
            new CategoryQuery(category)));

    private static async Task<Result<CategorySubscription, PortError>> Map(
        Task<Result<SubscriptionWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<CategorySubscription, PortError>.Ok(result.Value!.ToSubscription())
            : Result<CategorySubscription, PortError>.Err(result.Error!);
    }

    private static async Task<Result<CategorySubscription?, PortError>> MapOptional(
        Task<Result<SubscriptionWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<CategorySubscription?, PortError>.Ok(result.Value?.ToSubscription())
            : Result<CategorySubscription?, PortError>.Err(result.Error!);
    }

    private static async Task<Result<IReadOnlyList<CategorySubscription>, PortError>> MapList(
        Task<Result<List<SubscriptionWire>, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<IReadOnlyList<CategorySubscription>, PortError>.Ok(
                result.Value!.Select(wire => wire.ToSubscription()).ToList())
            : Result<IReadOnlyList<CategorySubscription>, PortError>.Err(result.Error!);
    }
}

public sealed class BusFeedbackRepository(IMessageBus bus) : IFeedbackRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<ArticleFeedback, PortError>> Save(ArticleFeedback feedback) =>
        Map(_client.Ask<FeedbackWire>(BusSubjects.FeedbackSave, FeedbackWire.From(feedback)));

    public Task<Result<ArticleFeedback?, PortError>> FindById(string id) =>
        MapOptional(_client.Ask<FeedbackWire?>(BusSubjects.FeedbackFindById, new IdQuery(id)));

    public async Task<Result<IReadOnlyList<ArticleFeedback>, PortError>> ListForTriage()
    {
        var result = await _client.Ask<List<FeedbackWire>>(BusSubjects.FeedbackListForTriage, new EmptyQuery());
        return result.IsOk
            ? Result<IReadOnlyList<ArticleFeedback>, PortError>.Ok(
                result.Value!.Select(wire => wire.ToFeedback()).ToList())
            : Result<IReadOnlyList<ArticleFeedback>, PortError>.Err(result.Error!);
    }

    private static async Task<Result<ArticleFeedback, PortError>> Map(Task<Result<FeedbackWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<ArticleFeedback, PortError>.Ok(result.Value!.ToFeedback())
            : Result<ArticleFeedback, PortError>.Err(result.Error!);
    }

    private static async Task<Result<ArticleFeedback?, PortError>> MapOptional(
        Task<Result<FeedbackWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<ArticleFeedback?, PortError>.Ok(result.Value?.ToFeedback())
            : Result<ArticleFeedback?, PortError>.Err(result.Error!);
    }
}

public sealed class BusArticleRequestRepository(IMessageBus bus) : IArticleRequestRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<ArticleRequest, PortError>> Save(ArticleRequest request) =>
        Map(_client.Ask<ArticleRequestWire>(BusSubjects.ArticleRequestsSave, ArticleRequestWire.From(request)));

    public Task<Result<ArticleRequest?, PortError>> FindById(string id) =>
        MapOptional(_client.Ask<ArticleRequestWire?>(BusSubjects.ArticleRequestsFindById, new IdQuery(id)));

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForTriage() =>
        MapList(_client.Ask<List<ArticleRequestWire>>(BusSubjects.ArticleRequestsListForTriage, new EmptyQuery()));

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForArticle(string articleId) =>
        MapList(_client.Ask<List<ArticleRequestWire>>(
            BusSubjects.ArticleRequestsListForArticle,
            new ArticleIdQuery(articleId)));

    private static async Task<Result<ArticleRequest, PortError>> Map(
        Task<Result<ArticleRequestWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<ArticleRequest, PortError>.Ok(result.Value!.ToRequest())
            : Result<ArticleRequest, PortError>.Err(result.Error!);
    }

    private static async Task<Result<ArticleRequest?, PortError>> MapOptional(
        Task<Result<ArticleRequestWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<ArticleRequest?, PortError>.Ok(result.Value?.ToRequest())
            : Result<ArticleRequest?, PortError>.Err(result.Error!);
    }

    private static async Task<Result<IReadOnlyList<ArticleRequest>, PortError>> MapList(
        Task<Result<List<ArticleRequestWire>, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<IReadOnlyList<ArticleRequest>, PortError>.Ok(
                result.Value!.Select(wire => wire.ToRequest()).ToList())
            : Result<IReadOnlyList<ArticleRequest>, PortError>.Err(result.Error!);
    }
}

public sealed class BusNotificationRepository(IMessageBus bus) : INotificationRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<InboxNotification, PortError>> Save(InboxNotification notification) =>
        Map(_client.Ask<InboxWire>(BusSubjects.InboxSave, InboxWire.From(notification)));

    public Task<Result<InboxNotification?, PortError>> FindById(string id) =>
        MapOptional(_client.Ask<InboxWire?>(BusSubjects.InboxFindById, new IdQuery(id)));

    public async Task<Result<IReadOnlyList<InboxNotification>, PortError>> ListInbox(string recipientUid)
    {
        var result = await _client.Ask<List<InboxWire>>(BusSubjects.InboxListInbox, new UidQuery(recipientUid));
        return result.IsOk
            ? Result<IReadOnlyList<InboxNotification>, PortError>.Ok(
                result.Value!.Select(wire => wire.ToNotification()).ToList())
            : Result<IReadOnlyList<InboxNotification>, PortError>.Err(result.Error!);
    }

    /// <summary>
    /// One round trip whatever the inbox holds, where the default reads the
    /// whole inbox and writes each unread row back over the wire on its own.
    /// </summary>
    public Task<Result<int, PortError>> MarkAllRead(string recipientUid, string at) =>
        _client.Ask<int>(BusSubjects.InboxMarkAllRead, new MarkAllReadCommand(recipientUid, at));

    private static async Task<Result<InboxNotification, PortError>> Map(Task<Result<InboxWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<InboxNotification, PortError>.Ok(result.Value!.ToNotification())
            : Result<InboxNotification, PortError>.Err(result.Error!);
    }

    private static async Task<Result<InboxNotification?, PortError>> MapOptional(
        Task<Result<InboxWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<InboxNotification?, PortError>.Ok(result.Value?.ToNotification())
            : Result<InboxNotification?, PortError>.Err(result.Error!);
    }
}

public sealed class BusProfileRepository(IMessageBus bus) : IProfileRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<UserProfile, PortError>> Save(UserProfile profile) =>
        Map(_client.Ask<ProfileWire>(BusSubjects.ProfilesSave, ProfileWire.From(profile)));

    public Task<Result<UserProfile?, PortError>> FindByUid(string uid) =>
        MapOptional(_client.Ask<ProfileWire?>(BusSubjects.ProfilesFindByUid, new UidQuery(uid)));

    private static async Task<Result<UserProfile, PortError>> Map(Task<Result<ProfileWire, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<UserProfile, PortError>.Ok(result.Value!.ToProfile())
            : Result<UserProfile, PortError>.Err(result.Error!);
    }

    private static async Task<Result<UserProfile?, PortError>> MapOptional(
        Task<Result<ProfileWire?, PortError>> pending)
    {
        var result = await pending;
        return result.IsOk
            ? Result<UserProfile?, PortError>.Ok(result.Value?.ToProfile())
            : Result<UserProfile?, PortError>.Err(result.Error!);
    }
}

public sealed class BusHelpfulnessRepository(IMessageBus bus) : IHelpfulnessRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<HelpfulnessVote, PortError>> Record(HelpfulnessVote vote) =>
        _client.Ask<HelpfulnessVote>(BusSubjects.HelpfulnessRecord, vote);

    public async Task<Result<IReadOnlyList<HelpfulnessVote>, PortError>> ListForSlug(string slug)
    {
        var result = await _client.Ask<List<HelpfulnessVote>>(
            BusSubjects.HelpfulnessListForSlug,
            new SlugQuery(slug));
        return result.IsOk
            ? Result<IReadOnlyList<HelpfulnessVote>, PortError>.Ok(result.Value!)
            : Result<IReadOnlyList<HelpfulnessVote>, PortError>.Err(result.Error!);
    }
}

public sealed class BusPrintAuditRepository(IMessageBus bus) : IPrintAuditRepository
{
    private readonly BusClient _client = new(bus);

    public Task<Result<PrintAudit, PortError>> Record(PrintAudit entry) =>
        _client.Ask<PrintAudit>(BusSubjects.PrintsRecord, entry);

    public async Task<Result<IReadOnlyList<PrintAudit>, PortError>> ListForArticle(string articleId)
    {
        var result = await _client.Ask<List<PrintAudit>>(
            BusSubjects.PrintsListForArticle,
            new ArticleIdQuery(articleId));
        return result.IsOk
            ? Result<IReadOnlyList<PrintAudit>, PortError>.Ok(result.Value!)
            : Result<IReadOnlyList<PrintAudit>, PortError>.Err(result.Error!);
    }
}


public sealed class BusAppearanceRepository(IMessageBus bus) : IAppearanceRepository
{
    private readonly BusClient _client = new(bus);

    public async Task<Result<SiteAppearance, PortError>> Load()
    {
        var result = await _client.Ask<AppearanceWire>(BusSubjects.AppearanceLoad, new EmptyQuery());
        return result.IsOk
            ? Result<SiteAppearance, PortError>.Ok(result.Value!.ToAppearance())
            : Result<SiteAppearance, PortError>.Err(result.Error!);
    }

    public async Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance)
    {
        var result = await _client.Ask<AppearanceWire>(
            BusSubjects.AppearanceSave,
            AppearanceWire.From(appearance));
        return result.IsOk
            ? Result<SiteAppearance, PortError>.Ok(result.Value!.ToAppearance())
            : Result<SiteAppearance, PortError>.Err(result.Error!);
    }
}

/// <summary>
/// Sign-in counters kept by the data store, so every API instance decides
/// against the same numbers. See <see cref="ILoginThrottle"/> for why that
/// matters more than the counting itself.
/// </summary>
public sealed class BusLoginThrottle(IMessageBus bus) : ILoginThrottle
{
    private readonly BusClient _client = new(bus);

    public Task<Result<string?, PortError>> RefusedUntil(IReadOnlyList<string> subjects, string now) =>
        Until(BusSubjects.LoginThrottleRefusedUntil, subjects, now, LoginThrottlePolicy.Default);

    public Task<Result<string?, PortError>> Fail(
        IReadOnlyList<string> subjects,
        string now,
        LoginThrottlePolicy policy) =>
        Until(BusSubjects.LoginThrottleFail, subjects, now, policy);

    public Task<Result<int, PortError>> Succeed(IReadOnlyList<string> subjects) =>
        _client.Ask<int>(
            BusSubjects.LoginThrottleSucceed,
            Query(subjects, string.Empty, LoginThrottlePolicy.Default));

    /// <summary>
    /// The policy travels with the request so the thresholds are configured in
    /// one place, not once here and again in every store that counts.
    /// </summary>
    private static LoginSubjectsQuery Query(
        IReadOnlyList<string> subjects,
        string now,
        LoginThrottlePolicy policy) =>
        new(subjects, now, policy.MaxFailures, policy.Window.TotalMilliseconds, policy.Refusal.TotalMilliseconds);

    private async Task<Result<string?, PortError>> Until(
        string subject,
        IReadOnlyList<string> subjects,
        string now,
        LoginThrottlePolicy policy)
    {
        var result = await _client.Ask<RefusedUntilReply>(subject, Query(subjects, now, policy));
        return result.IsOk
            ? Result<string?, PortError>.Ok(result.Value!.RefusedUntil)
            : Result<string?, PortError>.Err(result.Error!);
    }
}

/// <summary>
/// Live sessions kept by the data store, so a logout on one instance is a
/// logout on all of them. See <see cref="ISessionRegistry"/>.
/// </summary>
public sealed class BusSessionRegistry(IMessageBus bus) : ISessionRegistry
{
    private readonly BusClient _client = new(bus);

    public async Task<Result<LiveSession, PortError>> Open(LiveSession session)
    {
        var result = await _client.Ask<LiveSessionWire>(
            BusSubjects.SessionsOpen,
            LiveSessionWire.From(session));
        return result.IsOk
            ? Result<LiveSession, PortError>.Ok(result.Value!.ToSession())
            : Result<LiveSession, PortError>.Err(result.Error!);
    }

    public async Task<Result<LiveSession?, PortError>> Find(string id, string now)
    {
        var result = await _client.Ask<LiveSessionWire?>(
            BusSubjects.SessionsFind,
            new SessionLookup(id, now));
        return result.IsOk
            ? Result<LiveSession?, PortError>.Ok(result.Value?.ToSession())
            : Result<LiveSession?, PortError>.Err(result.Error!);
    }

    public Task<Result<int, PortError>> Revoke(string id) =>
        _client.Ask<int>(BusSubjects.SessionsRevoke, new IdQuery(id));

    public Task<Result<int, PortError>> RevokeAllFor(string uid) =>
        _client.Ask<int>(BusSubjects.SessionsRevokeAll, new UidCommand(uid));
}
