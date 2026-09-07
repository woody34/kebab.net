using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kebab.Infrastructure.Sql;

public sealed class KebabDbContext(DbContextOptions<KebabDbContext> options) : DbContext(options)
{
    public DbSet<ArticleRow> Articles => Set<ArticleRow>();
    public DbSet<ReviewRow> Reviews => Set<ReviewRow>();
    public DbSet<VerificationRow> Verifications => Set<VerificationRow>();
    public DbSet<BookmarkRow> Bookmarks => Set<BookmarkRow>();
    public DbSet<SubscriptionRow> Subscriptions => Set<SubscriptionRow>();
    public DbSet<FeedbackRow> Feedback => Set<FeedbackRow>();
    public DbSet<ArticleRequestRow> ArticleRequests => Set<ArticleRequestRow>();
    public DbSet<InboxRow> Inbox => Set<InboxRow>();
    public DbSet<ProfileRow> Profiles => Set<ProfileRow>();
    public DbSet<HelpfulnessRow> Helpfulness => Set<HelpfulnessRow>();
    public DbSet<PrintAuditRow> Prints => Set<PrintAuditRow>();
    public DbSet<AppearanceRow> Appearance => Set<AppearanceRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var strings = new ValueConverter<List<string>, string>(
            values => string.Join('\u001f', values),
            stored => stored.Length == 0 ? new List<string>() : stored.Split('\u001f').ToList());
        var stringComparer = new ValueComparer<List<string>>(
            (left, right) => left!.SequenceEqual(right!),
            values => values.Aggregate(0, HashCode.Combine),
            values => values.ToList());

        modelBuilder.Entity<ArticleRow>(entity =>
        {
            entity.ToTable("articles");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.Slug).IsUnique();
            entity.Property(row => row.RevisionsJson).HasColumnType("nvarchar(max)");
            entity.Property(row => row.AuditJson).HasColumnType("nvarchar(max)");
        });

        modelBuilder.Entity<ReviewRow>(entity =>
        {
            entity.ToTable("reviews");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.ArticleId);
            entity.Property(row => row.CommitRevisionIds).HasConversion(strings, stringComparer);
            entity.Property(row => row.Assignees).HasConversion(strings, stringComparer);
            entity.Property(row => row.VerdictsJson).HasColumnType("nvarchar(max)");
        });

        modelBuilder.Entity<VerificationRow>(entity =>
        {
            entity.ToTable("verifications");
            entity.HasKey(row => row.Slug);
        });

        modelBuilder.Entity<BookmarkRow>(entity =>
        {
            entity.ToTable("bookmarks");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.Uid);
        });

        modelBuilder.Entity<SubscriptionRow>(entity =>
        {
            entity.ToTable("subscriptions");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.Uid);
            entity.HasIndex(row => row.Category);
        });

        modelBuilder.Entity<FeedbackRow>(entity =>
        {
            entity.ToTable("feedback");
            entity.HasKey(row => row.Id);
        });

        modelBuilder.Entity<ArticleRequestRow>(entity =>
        {
            entity.ToTable("article_requests");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.ArticleId);
        });

        modelBuilder.Entity<InboxRow>(entity =>
        {
            entity.ToTable("inbox");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.RecipientUid);
        });

        modelBuilder.Entity<ProfileRow>(entity =>
        {
            entity.ToTable("profiles");
            entity.HasKey(row => row.Uid);
        });

        modelBuilder.Entity<HelpfulnessRow>(entity =>
        {
            entity.ToTable("helpfulness");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.Slug);
        });

        modelBuilder.Entity<PrintAuditRow>(entity =>
        {
            entity.ToTable("print_audits");
            entity.HasKey(row => row.Id);
            entity.HasIndex(row => row.ArticleId);
        });

        modelBuilder.Entity<AppearanceRow>(entity =>
        {
            entity.ToTable("appearance");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Json).HasColumnType("nvarchar(max)");
        });
    }
}
