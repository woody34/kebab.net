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
