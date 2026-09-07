using Kebab.Domain;
using Microsoft.EntityFrameworkCore;

namespace Kebab.Infrastructure.Sql;

public sealed class SqlArticleRepository(IDbContextFactory<KebabDbContext> factory) : IArticleRepository
{
    public async Task<Result<Article?, PortError>> FindBySlug(string slug)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = await db.Articles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Slug == slug);
            return Result<Article?, PortError>.Ok(row?.ToArticle());
        }
        catch (Exception error)
        {
            return Result<Article?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<Article?, PortError>> FindById(string id)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = await db.Articles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == id);
            return Result<Article?, PortError>.Ok(row?.ToArticle());
        }
        catch (Exception error)
        {
            return Result<Article?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<Article, PortError>> Create(Article article)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            db.Articles.Add(ArticleRow.From(article));
            await db.SaveChangesAsync();
            return Result<Article, PortError>.Ok(article);
        }
        catch (Exception error) when (SqlErrors.IsUnique(error))
        {
            return Result<Article, PortError>.Err(new PortError.SlugConflict(article.Slug));
        }
        catch (Exception error)
        {
            return Result<Article, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<Article, PortError>> Save(Article article)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var incoming = ArticleRow.From(article);
            var existing = await db.Articles.FirstOrDefaultAsync(candidate => candidate.Id == article.Id);
            if (existing is null)
            {
                db.Articles.Add(incoming);
            }
            else
            {
                existing.CopyFrom(incoming);
            }

            await db.SaveChangesAsync();
            return Result<Article, PortError>.Ok(article);
        }
        catch (Exception error) when (SqlErrors.IsUnique(error))
        {
            return Result<Article, PortError>.Err(new PortError.SlugConflict(article.Slug));
        }
        catch (Exception error)
        {
            return Result<Article, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    /// <summary>
    /// Revisions and audit live in one JSON column each, so the columns are
    /// rewritten either way; what a patch saves here is the round trip. The
    /// caller already holds the patched article, so this is one UPDATE with no
    /// SELECT in front of it, touching only the three columns a change can
    /// reach. Slug, category and title are not among them, so the unique-slug
    /// conflict Save has to guard against cannot arise.
    /// </summary>
    public async Task<Result<Article, PortError>> Patch(Article article, ArticlePatch patch)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = ArticleRow.From(article);
            var updated = await db.Articles
                .Where(candidate => candidate.Id == article.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.PublishedRevisionId, row.PublishedRevisionId)
                    .SetProperty(candidate => candidate.RevisionsJson, row.RevisionsJson)
                    .SetProperty(candidate => candidate.AuditJson, row.AuditJson));

            return updated == 1
                ? Result<Article, PortError>.Ok(article)
                : Result<Article, PortError>.Err(new PortError.Backend(
                    $"Cannot patch article \"{article.Id}\": no such article"));
        }
        catch (Exception error)
        {
            return Result<Article, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<IReadOnlyList<Article>, PortError>> FindPublished()
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await db.Articles.AsNoTracking()
                .Where(row => row.PublishedRevisionId != null)
                .OrderBy(row => row.Slug)
                .ToListAsync();
            var articles = rows
                .Select(row => row.ToArticle())
                .Where(article => article.PublishedRevision() is not null)
                .ToList();
            return Result<IReadOnlyList<Article>, PortError>.Ok(articles);
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<Article>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<IReadOnlyList<Article>, PortError>> FindByRevisionStatus(ArticleStatus status)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await db.Articles.AsNoTracking()
                .OrderBy(row => row.Slug)
                .ToListAsync();
            var articles = rows
                .Select(row => row.ToArticle())
                .Where(article => article.Revisions().Any(revision => revision.Status == status))
                .ToList();
            return Result<IReadOnlyList<Article>, PortError>.Ok(articles);
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<Article>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}

public sealed class SqlReviewRepository(IDbContextFactory<KebabDbContext> factory) : IReviewRepository
{
    public async Task<Result<Review?, PortError>> FindOpenByArticle(Article article)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await db.Reviews.AsNoTracking()
                .Where(row => row.ArticleId == article.Id)
                .OrderByDescending(row => row.CreatedAt)
                .ToListAsync();
            var open = Reviews.FirstOpen(rows.Select(row => row.ToReview()), article);
            return Result<Review?, PortError>.Ok(open);
        }
        catch (Exception error)
        {
            return Result<Review?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<Review?, PortError>> FindByArticleId(string articleId)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = await db.Reviews.AsNoTracking()
                .Where(candidate => candidate.ArticleId == articleId)
                .OrderByDescending(candidate => candidate.CreatedAt)
                .FirstOrDefaultAsync();
            return Result<Review?, PortError>.Ok(row?.ToReview());
        }
        catch (Exception error)
        {
            return Result<Review?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<Review, PortError>> Save(Review review)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var incoming = ReviewRow.From(review);
            var existing = await db.Reviews.FirstOrDefaultAsync(candidate => candidate.Id == review.Id);
            if (existing is null)
            {
                db.Reviews.Add(incoming);
            }
            else
            {
                existing.CopyFrom(incoming);
            }

            await db.SaveChangesAsync();
            return Result<Review, PortError>.Ok(review);
        }
        catch (Exception error)
        {
            return Result<Review, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    /// <summary>One UPDATE, no SELECT; see the article repository.</summary>
    public async Task<Result<Review, PortError>> Patch(Review review, ReviewPatch patch)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = ReviewRow.From(review);
            var updated = await db.Reviews
                .Where(candidate => candidate.Id == review.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.HeadRevisionId, row.HeadRevisionId)
                    .SetProperty(candidate => candidate.CommitRevisionIds, row.CommitRevisionIds)
                    .SetProperty(candidate => candidate.Assignees, row.Assignees)
                    .SetProperty(candidate => candidate.VerdictsJson, row.VerdictsJson));

            return updated == 1
                ? Result<Review, PortError>.Ok(review)
                : Result<Review, PortError>.Err(new PortError.Backend(
                    $"Cannot patch review \"{review.Id}\": no such review"));
        }
        catch (Exception error)
        {
            return Result<Review, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await db.Reviews.AsNoTracking()
                .Where(row => row.ArticleId == articleId)
                .OrderByDescending(row => row.CreatedAt)
                .ToListAsync();
            return Result<IReadOnlyList<Review>, PortError>.Ok(rows.Select(row => row.ToReview()).ToList());
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<Review>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}

public sealed class SqlVerificationRepository(IDbContextFactory<KebabDbContext> factory) : IVerificationRepository
{
    public async Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var incoming = VerificationRow.From(entry);
            var existing = await db.Verifications.FirstOrDefaultAsync(candidate => candidate.Slug == entry.Slug);
            if (existing is null)
            {
                db.Verifications.Add(incoming);
            }
            else
            {
                existing.Outcome = incoming.Outcome;
                existing.RunId = incoming.RunId;
                existing.ReportedAt = incoming.ReportedAt;
            }

            await db.SaveChangesAsync();
            return Result<VerificationEntry, PortError>.Ok(entry);
        }
        catch (Exception error)
        {
            return Result<VerificationEntry, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var row = await db.Verifications.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Slug == slug);
            return Result<VerificationEntry?, PortError>.Ok(row?.ToEntry());
        }
        catch (Exception error)
        {
            return Result<VerificationEntry?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }

    public async Task<Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>> FindBySlugs(
        IReadOnlyCollection<string> slugs)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var wanted = slugs.ToList();
            var rows = await db.Verifications.AsNoTracking()
                .Where(candidate => wanted.Contains(candidate.Slug))
                .ToListAsync();
            return Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>.Ok(
                rows.ToDictionary(row => row.Slug, row => row.ToEntry(), StringComparer.Ordinal));
        }
        catch (Exception error)
        {
            return Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>.Err(
                new PortError.Backend(error.Message));
        }
    }
}
