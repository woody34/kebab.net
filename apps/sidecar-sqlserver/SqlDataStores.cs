using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Kebab.Infrastructure.Sql;

internal static class SqlErrors
{
    public static bool IsUnique(Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number is 2601 or 2627)
            {
                return true;
            }
        }

        return false;
    }
}

internal sealed class SqlContextFactory(DbContextOptions<KebabDbContext> options) : IDbContextFactory<KebabDbContext>
{
    public KebabDbContext CreateDbContext() => new(options);

    public Task<KebabDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}

/// <summary>SQL Server store bodies. The sidecar maps these into <c>DataStores</c>.</summary>
public sealed class SqlStores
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
    public required IAppearanceRepository Appearance { get; init; }

    /// <summary>
    /// Kept in this process rather than in SQL. One sidecar answers for every
    /// API instance in the topologies that use this store, so the counters are
    /// already shared where it counts, and sign-in attempts are the wrong shape
    /// for a table that would need sweeping.
    /// </summary>
    public ILoginThrottle LoginThrottle { get; } = new LocalLoginThrottle();

    /// <summary>
    /// Also kept in this process. One sidecar answers for every API instance
    /// in the topologies that use this store, so revoking here revokes for all
    /// of them, which is the property that matters.
    /// </summary>
    public ISessionRegistry Sessions { get; } = new LocalSessionRegistry();

    public DataStores ToDataStores() =>
        new()
        {
            Articles = Articles,
            Reviews = Reviews,
            Verifications = Verifications,
            Bookmarks = Bookmarks,
            Subscriptions = Subscriptions,
            Feedback = Feedback,
            ArticleRequests = ArticleRequests,
            Inbox = Inbox,
            Profiles = Profiles,
            Helpfulness = Helpfulness,
            Prints = Prints,
            Appearance = Appearance,
            LoginThrottle = LoginThrottle,
            Sessions = Sessions,
        };

    public static SqlStores Connect(string connectionString)
    {
        var options = new DbContextOptionsBuilder<KebabDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        using (var db = new KebabDbContext(options))
        {
            db.Database.EnsureCreated();
        }

        var factory = new SqlContextFactory(options);
        return new SqlStores
        {
            Articles = new SqlArticleRepository(factory),
            Reviews = new SqlReviewRepository(factory),
            Verifications = new SqlVerificationRepository(factory),
            Bookmarks = new SqlBookmarkRepository(factory),
            Subscriptions = new SqlSubscriptionRepository(factory),
            Feedback = new SqlFeedbackRepository(factory),
            ArticleRequests = new SqlArticleRequestRepository(factory),
            Inbox = new SqlNotificationRepository(factory),
            Profiles = new SqlProfileRepository(factory),
            Helpfulness = new SqlHelpfulnessRepository(factory),
            Prints = new SqlPrintAuditRepository(factory),
            Appearance = new SqlAppearanceRepository(factory),
        };
    }
}
