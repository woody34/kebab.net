using System.Text.Json;
using Kebab.Domain;
using Microsoft.Extensions.Hosting;

namespace Kebab.Infrastructure.Bus;

/// <summary>
/// In-process data plugin: subscribes to <c>kebab.data.*</c> and forwards to
/// inner stores. Handlers are bound in the constructor so they exist before
/// the first request.
/// </summary>
public sealed class DataPlugin : IHostedService, IDisposable
{
    private readonly List<IDisposable> _bindings = [];

    public DataPlugin(IMessageBus bus, DataStores stores)
    {
        Bind(bus, BusSubjects.ArticlesFindBySlug, async (SlugQuery query, CancellationToken _) =>
            Map(await stores.Articles.FindBySlug(query.Slug), article => article is null ? null : ArticleWire.From(article)));
        Bind(bus, BusSubjects.ArticlesFindById, async (IdQuery query, CancellationToken _) =>
            Map(await stores.Articles.FindById(query.Id), article => article is null ? null : ArticleWire.From(article)));
        Bind(bus, BusSubjects.ArticlesCreate, async (ArticleWire wire, CancellationToken _) =>
            Map(await stores.Articles.Create(wire.ToArticle()), ArticleWire.From));
        Bind(bus, BusSubjects.ArticlesSave, async (ArticleWire wire, CancellationToken _) =>
            Map(await stores.Articles.Save(wire.ToArticle()), ArticleWire.From));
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
            _bindings.Add(bus.Reply(subject, async (payload, cancellationToken) =>
        {
            BusRequest request;
            try
            {
                request = BusJson.Deserialize<BusRequest>(payload.Span);
            }
            catch (Exception error)
            {
                return BusReply.Fail("unknown", new PortError.Backend(error.Message));
            }

            try
            {
                var incoming = request.Payload.Deserialize<TRequest>(BusJson.Options)
                    ?? throw new InvalidOperationException($"Request payload missing for {subject}.");
                var result = await handle(incoming, cancellationToken);
                return result.IsOk
                    ? BusReply.OkBody(request.RequestId, result.Value)
                    : BusReply.Fail(request.RequestId, result.Error!);
            }
            catch (Exception error)
            {
                return BusReply.Fail(request.RequestId, new PortError.Backend(error.Message));
            }
        }));
        }
    }

    private static Result<TOut, PortError> Map<TIn, TOut>(Result<TIn, PortError> result, Func<TIn, TOut> map) =>
        result.Map(map);
}
