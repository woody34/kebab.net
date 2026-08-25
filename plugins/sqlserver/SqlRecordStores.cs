using Kebab.Domain;
using Microsoft.EntityFrameworkCore;

namespace Kebab.Infrastructure.Sql;

public sealed class SqlBookmarkRepository(IDbContextFactory<KebabDbContext> factory) : IBookmarkRepository
{
    public Task<Result<Bookmark, PortError>> Save(Bookmark bookmark) =>
        SqlQueries.Upsert(factory, db => db.Bookmarks, row => row.Id == bookmark.Id, BookmarkRow.From(bookmark), row => row.ToRecord());

    public Task<Result<Bookmark?, PortError>> Find(string uid, string slug) =>
        SqlQueries.One(factory, db => db.Bookmarks, row => row.Id == Bookmark.ComposeId(uid, slug), row => row.ToRecord());

    public Task<Result<IReadOnlyList<Bookmark>, PortError>> ListSaved(string uid) =>
        SqlQueries.Many(
            factory,
            db => db.Bookmarks,
            row => row.Uid == uid && row.RedactedAt == null,
            row => row.CreatedAt,
            row => row.ToRecord());
}

public sealed class SqlSubscriptionRepository(IDbContextFactory<KebabDbContext> factory) : ISubscriptionRepository
{
    public Task<Result<CategorySubscription, PortError>> Save(CategorySubscription subscription) =>
        SqlQueries.Upsert(
            factory,
            db => db.Subscriptions,
            row => row.Id == subscription.Id,
            SubscriptionRow.From(subscription),
            row => row.ToRecord());

    public Task<Result<CategorySubscription?, PortError>> Find(string uid, string category) =>
        SqlQueries.One(
            factory,
            db => db.Subscriptions,
            row => row.Id == CategorySubscription.ComposeId(uid, category),
            row => row.ToRecord());

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowed(string uid) =>
        SqlQueries.Many(
            factory,
            db => db.Subscriptions,
            row => row.Uid == uid && row.RedactedAt == null,
            row => row.CreatedAt,
            row => row.ToRecord());

    public Task<Result<IReadOnlyList<CategorySubscription>, PortError>> ListFollowers(string category) =>
        SqlQueries.Many(
            factory,
            db => db.Subscriptions,
            row => row.Category == category && row.RedactedAt == null,
            row => row.CreatedAt,
            row => row.ToRecord());
}

public sealed class SqlFeedbackRepository(IDbContextFactory<KebabDbContext> factory) : IFeedbackRepository
{
    public Task<Result<ArticleFeedback, PortError>> Save(ArticleFeedback feedback) =>
        SqlQueries.Upsert(factory, db => db.Feedback, row => row.Id == feedback.Id, FeedbackRow.From(feedback), row => row.ToRecord());

    public Task<Result<ArticleFeedback?, PortError>> FindById(string id) =>
        SqlQueries.One(factory, db => db.Feedback, row => row.Id == id, row => row.ToRecord());

    public Task<Result<IReadOnlyList<ArticleFeedback>, PortError>> ListForTriage() =>
        SqlQueries.Many(factory, db => db.Feedback, _ => true, row => row.CreatedAt, row => row.ToRecord());
}

public sealed class SqlArticleRequestRepository(IDbContextFactory<KebabDbContext> factory) : IArticleRequestRepository
{
    public Task<Result<ArticleRequest, PortError>> Save(ArticleRequest request) =>
        SqlQueries.Upsert(
            factory,
            db => db.ArticleRequests,
            row => row.Id == request.Id,
            ArticleRequestRow.From(request),
            row => row.ToRecord());

    public Task<Result<ArticleRequest?, PortError>> FindById(string id) =>
        SqlQueries.One(factory, db => db.ArticleRequests, row => row.Id == id, row => row.ToRecord());

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForTriage() =>
        SqlQueries.Many(factory, db => db.ArticleRequests, _ => true, row => row.CreatedAt, row => row.ToRecord());

    public Task<Result<IReadOnlyList<ArticleRequest>, PortError>> ListForArticle(string articleId) =>
        SqlQueries.Many(
            factory,
            db => db.ArticleRequests,
            row => row.ArticleId == articleId,
            row => row.CreatedAt,
            row => row.ToRecord());
}

public sealed class SqlNotificationRepository(IDbContextFactory<KebabDbContext> factory) : INotificationRepository
{
    public Task<Result<InboxNotification, PortError>> Save(InboxNotification notification) =>
        SqlQueries.Upsert(factory, db => db.Inbox, row => row.Id == notification.Id, InboxRow.From(notification), row => row.ToRecord());

    public Task<Result<InboxNotification?, PortError>> FindById(string id) =>
        SqlQueries.One(factory, db => db.Inbox, row => row.Id == id, row => row.ToRecord());

    public Task<Result<IReadOnlyList<InboxNotification>, PortError>> ListInbox(string recipientUid) =>
        SqlQueries.Many(
            factory,
            db => db.Inbox,
            row => row.RecipientUid == recipientUid && row.RedactedAt == null,
            row => row.CreatedAt,
            row => row.ToRecord());
}

public sealed class SqlProfileRepository(IDbContextFactory<KebabDbContext> factory) : IProfileRepository
{
    public Task<Result<UserProfile, PortError>> Save(UserProfile profile) =>
        SqlQueries.Upsert(factory, db => db.Profiles, row => row.Uid == profile.Uid, ProfileRow.From(profile), row => row.ToRecord());

    public async Task<Result<UserProfile?, PortError>> FindByUid(string uid)
    {
        var found = await SqlQueries.One(factory, db => db.Profiles, row => row.Uid == uid, row => row.ToRecord());
        if (!found.IsOk)
        {
            return found;
        }

        return Result<UserProfile?, PortError>.Ok(found.Value is { RedactedAt: null } ? found.Value : null);
    }
}

public sealed class SqlHelpfulnessRepository(IDbContextFactory<KebabDbContext> factory) : IHelpfulnessRepository
{
    public async Task<Result<HelpfulnessVote, PortError>> Record(HelpfulnessVote vote)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            db.Helpfulness.Add(HelpfulnessRow.From(vote));
            await db.SaveChangesAsync();
            return Result<HelpfulnessVote, PortError>.Ok(vote);
        }
        catch (Exception error)
        {
            return Result<HelpfulnessVote, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public Task<Result<IReadOnlyList<HelpfulnessVote>, PortError>> ListForSlug(string slug) =>
        SqlQueries.Many(
            factory,
            db => db.Helpfulness,
            row => row.Slug == slug,
            row => row.CreatedAt,
            row => row.ToRecord());
}

public sealed class SqlPrintAuditRepository(IDbContextFactory<KebabDbContext> factory) : IPrintAuditRepository
{
    public async Task<Result<PrintAudit, PortError>> Record(PrintAudit entry)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            db.Prints.Add(PrintAuditRow.From(entry));
            await db.SaveChangesAsync();
            return Result<PrintAudit, PortError>.Ok(entry);
        }
        catch (Exception error)
        {
            return Result<PrintAudit, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public Task<Result<IReadOnlyList<PrintAudit>, PortError>> ListForArticle(string articleId) =>
        SqlQueries.Many(
            factory,
            db => db.Prints,
            row => row.ArticleId == articleId,
            row => row.PrintedAt,
            row => row.ToRecord());
}

internal static class SqlQueries
{
    public static async Task<Result<TRecord, PortError>> Upsert<TRow, TRecord>(
        IDbContextFactory<KebabDbContext> factory,
        Func<KebabDbContext, DbSet<TRow>> set,
        System.Linq.Expressions.Expression<Func<TRow, bool>> match,
        TRow incoming,
        Func<TRow, TRecord> map)
        where TRow : class
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var existing = await set(db).FirstOrDefaultAsync(match);
            if (existing is null)
            {
                set(db).Add(incoming);
            }
            else
            {
                db.Entry(existing).CurrentValues.SetValues(incoming);
            }

            await db.SaveChangesAsync();
            return Result<TRecord, PortError>.Ok(map(incoming));
        }
        catch (Exception error)
        {
            return Result<TRecord, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public static async Task<Result<TRecord?, PortError>> One<TRow, TRecord>(
        IDbContextFactory<KebabDbContext> factory,
        Func<KebabDbContext, DbSet<TRow>> set,
        System.Linq.Expressions.Expression<Func<TRow, bool>> match,
        Func<TRow, TRecord> map)
        where TRow : class
        where TRecord : class
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = await set(db).AsNoTracking().FirstOrDefaultAsync(match);
            return Result<TRecord?, PortError>.Ok(row is null ? null : map(row));
        }
        catch (Exception error)
        {
            return Result<TRecord?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public static async Task<Result<IReadOnlyList<TRecord>, PortError>> Many<TRow, TRecord>(
        IDbContextFactory<KebabDbContext> factory,
        Func<KebabDbContext, DbSet<TRow>> set,
        System.Linq.Expressions.Expression<Func<TRow, bool>> match,
        System.Linq.Expressions.Expression<Func<TRow, string>> order,
        Func<TRow, TRecord> map)
        where TRow : class
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await set(db).AsNoTracking().Where(match).OrderByDescending(order).ToListAsync();
            return Result<IReadOnlyList<TRecord>, PortError>.Ok(rows.Select(map).ToList());
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<TRecord>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}


public sealed class SqlAppearanceRepository(IDbContextFactory<KebabDbContext> factory) : IAppearanceRepository
{
    public async Task<Result<SiteAppearance, PortError>> Load()
    {
        var found = await SqlQueries.One(factory, db => db.Appearance, row => row.Id == "site", row => row);
        if (!found.IsOk)
        {
            return Result<SiteAppearance, PortError>.Err(found.Error!);
        }

        if (found.Value is null || string.IsNullOrWhiteSpace(found.Value.Json))
        {
            return Result<SiteAppearance, PortError>.Ok(SiteAppearance.Empty);
        }

        try
        {
            var parsed = System.Text.Json.JsonSerializer.Deserialize<SiteAppearance>(found.Value.Json)
                ?? SiteAppearance.Empty;
            return Result<SiteAppearance, PortError>.Ok(parsed);
        }
        catch (Exception error)
        {
            return Result<SiteAppearance, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<SiteAppearance, PortError>> Save(SiteAppearance appearance)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(appearance);
        var row = new AppearanceRow { Id = "site", Json = json };
        var saved = await SqlQueries.Upsert(
            factory,
            db => db.Appearance,
            candidate => candidate.Id == "site",
            row,
            stored => stored);
        if (!saved.IsOk)
        {
            return Result<SiteAppearance, PortError>.Err(saved.Error!);
        }

        return Result<SiteAppearance, PortError>.Ok(appearance);
    }
}
