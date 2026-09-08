using Kebab.Domain;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// Data consumer: replies on <c>kebab.data.*</c> and forwards to inner stores.
/// The API never registers this when <c>KEBAB_BUS=nats</c>; compose sidecars
/// answer those subjects. Loopback tests bind it in-process so HTTP suites
/// stay hermetic. Handlers exist before the first request.
/// </summary>
public sealed class DataConsumer : IHostedService, IDisposable
{
    private readonly List<IDisposable> _bindings = [];

    public DataConsumer(IMessageBus bus, DataStores stores)
    {
        Bind(bus, BusSubjects.ArticlesFindBySlug, async (SlugQuery query, CancellationToken _) =>
            Map(await stores.Articles.FindBySlug(query.Slug), article => article is null ? null : ArticleWire.From(article)));
        Bind(bus, BusSubjects.ArticlesFindById, async (IdQuery query, CancellationToken _) =>
            Map(await stores.Articles.FindById(query.Id), article => article is null ? null : ArticleWire.From(article)));
        Bind(bus, BusSubjects.ArticlesCreate, async (ArticleWire wire, CancellationToken _) =>
            Map(await stores.Articles.Create(wire.ToArticle()), ArticleWire.From));
        Bind(bus, BusSubjects.ArticlesSave, async (ArticleWire wire, CancellationToken _) =>
            Map(await stores.Articles.Save(wire.ToArticle()), ArticleWire.From));
        Bind(bus, BusSubjects.ArticlesPatch, async (ArticlePatchWire wire, CancellationToken _) =>
            Map(await PatchArticle(stores, wire), _ => new WriteAck(true)));
        Bind(bus, BusSubjects.ArticlesFindPublished, async (EmptyQuery _, CancellationToken _) =>
            Map(await stores.Articles.FindPublished(), list => list.Select(ArticleWire.From).ToList()));
        Bind(bus, BusSubjects.ArticlesFindByRevisionStatus, async (StatusQuery query, CancellationToken _) =>
            Map(await stores.Articles.FindByRevisionStatus(query.Status), list => list.Select(ArticleWire.From).ToList()));

        Bind(bus, BusSubjects.ReviewsFindOpenByArticle, async (ArticleWire wire, CancellationToken _) =>
            Map(await stores.Reviews.FindOpenByArticle(wire.ToArticle()), review => review is null ? null : ReviewWire.From(review)));
        Bind(bus, BusSubjects.ReviewsFindByArticleId, async (ArticleIdQuery query, CancellationToken _) =>
            Map(await stores.Reviews.FindByArticleId(query.ArticleId), review => review is null ? null : ReviewWire.From(review)));
        Bind(bus, BusSubjects.ReviewsSave, async (ReviewWire wire, CancellationToken _) =>
            Map(await stores.Reviews.Save(wire.ToReview()), ReviewWire.From));
        Bind(bus, BusSubjects.ReviewsPatch, async (ReviewPatchWire wire, CancellationToken _) =>
            Map(await PatchReview(stores, wire), _ => new WriteAck(true)));
        Bind(bus, BusSubjects.ReviewsListByArticle, async (ArticleIdQuery query, CancellationToken _) =>
            Map(await stores.Reviews.ListByArticle(query.ArticleId), list => list.Select(ReviewWire.From).ToList()));

        Bind(bus, BusSubjects.VerificationsRecord, async (VerificationEntry entry, CancellationToken _) =>
            await stores.Verifications.Record(entry));
        Bind(bus, BusSubjects.VerificationsFindBySlug, async (SlugQuery query, CancellationToken _) =>
            await stores.Verifications.FindBySlug(query.Slug));
        Bind(bus, BusSubjects.VerificationsFindBySlugs, async (SlugsQuery query, CancellationToken _) =>
            await stores.Verifications.FindBySlugs(query.Slugs));

        Bind(bus, BusSubjects.BookmarksSave, async (BookmarkWire wire, CancellationToken _) =>
            Map(await stores.Bookmarks.Save(wire.ToBookmark()), BookmarkWire.From));
        Bind(bus, BusSubjects.BookmarksFind, async (UidSlugQuery query, CancellationToken _) =>
            Map(await stores.Bookmarks.Find(query.Uid, query.Slug), bookmark => bookmark is null ? null : BookmarkWire.From(bookmark)));
        Bind(bus, BusSubjects.BookmarksListSaved, async (UidQuery query, CancellationToken _) =>
            Map(await stores.Bookmarks.ListSaved(query.Uid), list => list.Select(BookmarkWire.From).ToList()));

        Bind(bus, BusSubjects.SubscriptionsSave, async (SubscriptionWire wire, CancellationToken _) =>
            Map(await stores.Subscriptions.Save(wire.ToSubscription()), SubscriptionWire.From));
        Bind(bus, BusSubjects.SubscriptionsFind, async (UidCategoryQuery query, CancellationToken _) =>
            Map(await stores.Subscriptions.Find(query.Uid, query.Category), item => item is null ? null : SubscriptionWire.From(item)));
        Bind(bus, BusSubjects.SubscriptionsListFollowed, async (UidQuery query, CancellationToken _) =>
            Map(await stores.Subscriptions.ListFollowed(query.Uid), list => list.Select(SubscriptionWire.From).ToList()));
        Bind(bus, BusSubjects.SubscriptionsListFollowers, async (CategoryQuery query, CancellationToken _) =>
            Map(await stores.Subscriptions.ListFollowers(query.Category), list => list.Select(SubscriptionWire.From).ToList()));

        Bind(bus, BusSubjects.FeedbackSave, async (FeedbackWire wire, CancellationToken _) =>
            Map(await stores.Feedback.Save(wire.ToFeedback()), FeedbackWire.From));
        Bind(bus, BusSubjects.FeedbackFindById, async (IdQuery query, CancellationToken _) =>
            Map(await stores.Feedback.FindById(query.Id), item => item is null ? null : FeedbackWire.From(item)));
        Bind(bus, BusSubjects.FeedbackListForTriage, async (EmptyQuery _, CancellationToken _) =>
            Map(await stores.Feedback.ListForTriage(), list => list.Select(FeedbackWire.From).ToList()));

        Bind(bus, BusSubjects.ArticleRequestsSave, async (ArticleRequestWire wire, CancellationToken _) =>
            Map(await stores.ArticleRequests.Save(wire.ToRequest()), ArticleRequestWire.From));
        Bind(bus, BusSubjects.ArticleRequestsFindById, async (IdQuery query, CancellationToken _) =>
            Map(await stores.ArticleRequests.FindById(query.Id), item => item is null ? null : ArticleRequestWire.From(item)));
        Bind(bus, BusSubjects.ArticleRequestsListForTriage, async (EmptyQuery _, CancellationToken _) =>
            Map(await stores.ArticleRequests.ListForTriage(), list => list.Select(ArticleRequestWire.From).ToList()));
        Bind(bus, BusSubjects.ArticleRequestsListForArticle, async (ArticleIdQuery query, CancellationToken _) =>
            Map(await stores.ArticleRequests.ListForArticle(query.ArticleId), list => list.Select(ArticleRequestWire.From).ToList()));

        Bind(bus, BusSubjects.InboxSave, async (InboxWire wire, CancellationToken _) =>
            Map(await stores.Inbox.Save(wire.ToNotification()), InboxWire.From));
        Bind(bus, BusSubjects.InboxFindById, async (IdQuery query, CancellationToken _) =>
            Map(await stores.Inbox.FindById(query.Id), item => item is null ? null : InboxWire.From(item)));
        Bind(bus, BusSubjects.InboxListInbox, async (UidQuery query, CancellationToken _) =>
            Map(await stores.Inbox.ListInbox(query.Uid), list => list.Select(InboxWire.From).ToList()));

        Bind(bus, BusSubjects.InboxMarkAllRead, async (MarkAllReadCommand command, CancellationToken _) =>
            await stores.Inbox.MarkAllRead(command.Uid, command.At));
        Bind(bus, BusSubjects.SessionsOpen, async (LiveSessionWire wire, CancellationToken _) =>
            Map(await stores.Sessions.Open(wire.ToSession()), LiveSessionWire.From));
        Bind(bus, BusSubjects.SessionsFind, async (SessionLookup query, CancellationToken _) =>
            Map(await stores.Sessions.Find(query.Id, query.Now), found => found is null ? null : LiveSessionWire.From(found)));
        Bind(bus, BusSubjects.SessionsRevoke, async (IdQuery query, CancellationToken _) =>
            await stores.Sessions.Revoke(query.Id));
        Bind(bus, BusSubjects.SessionsRevokeAll, async (UidCommand command, CancellationToken _) =>
            await stores.Sessions.RevokeAllFor(command.Uid));

        Bind(bus, BusSubjects.LoginThrottleRefusedUntil, async (LoginSubjectsQuery query, CancellationToken _) =>
            Map(await stores.LoginThrottle.RefusedUntil(query.Subjects, query.Now), until => new RefusedUntilReply(until)));
        Bind(bus, BusSubjects.LoginThrottleFail, async (LoginSubjectsQuery query, CancellationToken _) =>
            Map(
                await stores.LoginThrottle.Fail(
                    query.Subjects,
                    query.Now,
                    new LoginThrottlePolicy(
                        query.MaxFailures,
                        TimeSpan.FromMilliseconds(query.WindowMs),
                        TimeSpan.FromMilliseconds(query.RefusalMs))),
                until => new RefusedUntilReply(until)));
        Bind(bus, BusSubjects.LoginThrottleSucceed, async (LoginSubjectsQuery query, CancellationToken _) =>
            await stores.LoginThrottle.Succeed(query.Subjects));
        Bind(bus, BusSubjects.ProfilesSave, async (ProfileWire wire, CancellationToken _) =>
            Map(await stores.Profiles.Save(wire.ToProfile()), ProfileWire.From));
        Bind(bus, BusSubjects.ProfilesFindByUid, async (UidQuery query, CancellationToken _) =>
            Map(await stores.Profiles.FindByUid(query.Uid), item => item is null ? null : ProfileWire.From(item)));

        Bind(bus, BusSubjects.HelpfulnessRecord, async (HelpfulnessVote vote, CancellationToken _) =>
            await stores.Helpfulness.Record(vote));
        Bind(bus, BusSubjects.HelpfulnessListForSlug, async (SlugQuery query, CancellationToken _) =>
            await stores.Helpfulness.ListForSlug(query.Slug));

        Bind(bus, BusSubjects.PrintsRecord, async (PrintAudit entry, CancellationToken _) =>
            await stores.Prints.Record(entry));
        Bind(bus, BusSubjects.PrintsListForArticle, async (ArticleIdQuery query, CancellationToken _) =>
            await stores.Prints.ListForArticle(query.ArticleId));

        Bind(bus, BusSubjects.AppearanceLoad, async (EmptyQuery _, CancellationToken _) =>
            Map(await stores.Appearance.Load(), AppearanceWire.From));
        Bind(bus, BusSubjects.AppearanceSave, async (AppearanceWire wire, CancellationToken _) =>
            Map(await stores.Appearance.Save(wire.ToAppearance()), AppearanceWire.From));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        IDisposable[] bindings;
        lock (_bindings)
        {
            bindings = [.. _bindings];
            _bindings.Clear();
        }

        foreach (var binding in bindings)
        {
            binding.Dispose();
        }
    }

    private void Bind<TRequest, TResponse>(
        IMessageBus bus,
        string subject,
        Func<TRequest, CancellationToken, Task<Result<TResponse, PortError>>> handle)
    {
        lock (_bindings)
        {
            _bindings.Add(BusBinder.Reply(bus, subject, handle));
        }
    }

    private static Result<TOut, PortError> Map<TIn, TOut>(Result<TIn, PortError> result, Func<TIn, TOut> map) =>
        result.Map(map);

    /// <summary>
    /// A patch arrives without the entity, so the record is read and the patch
    /// applied to build one. A store that updates inside the document ignores
    /// it; one that rewrites the record needs it, and would have read the row
    /// anyway to do so.
    /// </summary>
    private static async Task<Result<Article, PortError>> PatchArticle(DataStores stores, ArticlePatchWire wire)
    {
        var found = await stores.Articles.FindById(wire.Id);
        if (!found.IsOk)
        {
            return Result<Article, PortError>.Err(found.Error!);
        }

        if (found.Value is not { } stored)
        {
            return Result<Article, PortError>.Err(new PortError.Backend(
                $"Cannot patch article \"{wire.Id}\": no such article"));
        }

        var patch = wire.ToPatch();
        return await stores.Articles.Patch(Article.FromState(stored.ToState().Apply(patch)), patch);
    }

    private static async Task<Result<Review, PortError>> PatchReview(DataStores stores, ReviewPatchWire wire)
    {
        var listed = await stores.Reviews.ListByArticle(wire.ArticleId);
        if (!listed.IsOk)
        {
            return Result<Review, PortError>.Err(listed.Error!);
        }

        if (listed.Value!.FirstOrDefault(review => review.Id == wire.Id) is not { } stored)
        {
            return Result<Review, PortError>.Err(new PortError.Backend(
                $"Cannot patch review \"{wire.Id}\": no such review"));
        }

        var patch = wire.ToPatch();
        return await stores.Reviews.Patch(stored.Apply(patch), patch);
    }
}
