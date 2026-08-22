using Kebab.Domain;
using MongoDB.Driver;

namespace Kebab.Infrastructure.Mongo;

public sealed class MongoArticleRepository : IArticleRepository
{
    private readonly IMongoCollection<ArticleDocument> _collection;

    public MongoArticleRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<ArticleDocument>("articles");
        _collection.Indexes.CreateOne(
            new CreateIndexModel<ArticleDocument>(
                Builders<ArticleDocument>.IndexKeys.Ascending(document => document.Slug),
                new CreateIndexOptions { Unique = true }));
    }

    public async Task<Result<Article?, PortError>> FindBySlug(string slug)
    {
        try
        {
            var document = await _collection.Find(candidate => candidate.Slug == slug).FirstOrDefaultAsync();
            return Result<Article?, PortError>.Ok(document?.ToArticle());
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
            var document = await _collection.Find(candidate => candidate.Id == id).FirstOrDefaultAsync();
            return Result<Article?, PortError>.Ok(document?.ToArticle());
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
            await _collection.InsertOneAsync(ArticleDocument.From(article));
            return Result<Article, PortError>.Ok(article);
        }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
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
            await _collection.ReplaceOneAsync(
                candidate => candidate.Id == article.Id,
                ArticleDocument.From(article),
                new ReplaceOptions { IsUpsert = true });
            return Result<Article, PortError>.Ok(article);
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
            var documents = await _collection.Find(_ => true).SortBy(document => document.Slug).ToListAsync();
            var articles = documents
                .Select(document => document.ToArticle())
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
            var documents = await _collection.Find(_ => true).SortBy(document => document.Slug).ToListAsync();
            var articles = documents
                .Select(document => document.ToArticle())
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

public sealed class MongoReviewRepository : IReviewRepository
{
    private readonly IMongoCollection<ReviewDocument> _collection;

    public MongoReviewRepository(IMongoDatabase database) =>
        _collection = database.GetCollection<ReviewDocument>("reviews");

    public async Task<Result<Review?, PortError>> FindOpenByArticle(string articleId, Article article)
    {
        try
        {
            var documents = await _collection
                .Find(document => document.ArticleId == articleId)
                .SortByDescending(document => document.CreatedAt)
                .ToListAsync();
            var open = Reviews.FirstOpen(documents.Select(document => document.ToReview()), article);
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
            var document = await _collection
                .Find(candidate => candidate.ArticleId == articleId)
                .SortByDescending(candidate => candidate.CreatedAt)
                .FirstOrDefaultAsync();
            return Result<Review?, PortError>.Ok(document?.ToReview());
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
            await _collection.ReplaceOneAsync(
                candidate => candidate.Id == review.Id,
                ReviewDocument.From(review),
                new ReplaceOptions { IsUpsert = true });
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
            var documents = await _collection
                .Find(document => document.ArticleId == articleId)
                .SortByDescending(document => document.CreatedAt)
                .ToListAsync();
            return Result<IReadOnlyList<Review>, PortError>.Ok(documents.Select(document => document.ToReview()).ToList());
        }
        catch (Exception error)
        {
            return Result<IReadOnlyList<Review>, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}

public sealed class MongoVerificationRepository : IVerificationRepository
{
    private readonly IMongoCollection<VerificationDocument> _collection;

    public MongoVerificationRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<VerificationDocument>("verifications");
        _collection.Indexes.CreateOne(
            new CreateIndexModel<VerificationDocument>(
                Builders<VerificationDocument>.IndexKeys.Ascending(document => document.Slug),
                new CreateIndexOptions { Unique = true }));
    }

    public async Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry)
    {
        try
        {
            await _collection.ReplaceOneAsync(
                candidate => candidate.Slug == entry.Slug,
                VerificationDocument.From(entry),
                new ReplaceOptions { IsUpsert = true });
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
            var document = await _collection.Find(candidate => candidate.Slug == slug).FirstOrDefaultAsync();
            return Result<VerificationEntry?, PortError>.Ok(document?.ToEntry());
        }
        catch (Exception error)
        {
            return Result<VerificationEntry?, PortError>.Err(new PortError.Backend(error.Message));
        }
    }
}

public sealed class ReviewDocument
{
    public string Id { get; set; } = "";
    public string ArticleId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? BaseRevisionId { get; set; }
    public string HeadRevisionId { get; set; } = "";
    public List<string> CommitRevisionIds { get; set; } = [];
    public List<string> Assignees { get; set; } = [];
    public List<VerdictDocument> Verdicts { get; set; } = [];
    public string CreatedAt { get; set; } = "";
    public string CreatedBy { get; set; } = "";

    public static ReviewDocument From(Review review) =>
        new()
        {
            Id = review.Id,
            ArticleId = review.ArticleId,
            Slug = review.Slug,
            BaseRevisionId = review.BaseRevisionId,
            HeadRevisionId = review.HeadRevisionId,
            CommitRevisionIds = [.. review.CommitRevisionIds],
            Assignees = [.. review.Assignees],
            Verdicts = review.Verdicts.Select(VerdictDocument.From).ToList(),
            CreatedAt = review.CreatedAt,
            CreatedBy = review.CreatedBy,
        };

    public Review ToReview() =>
        new()
        {
            Id = Id,
            ArticleId = ArticleId,
            Slug = Slug,
            BaseRevisionId = BaseRevisionId,
            HeadRevisionId = HeadRevisionId,
            CommitRevisionIds = [.. CommitRevisionIds],
            Assignees = [.. Assignees],
            Verdicts = Verdicts.Select(verdict => verdict.ToVerdict()).ToList(),
            CreatedAt = CreatedAt,
            CreatedBy = CreatedBy,
        };
}

public sealed class VerdictDocument
{
    public string Kind { get; set; } = "";
    public string ActorUid { get; set; } = "";
    public string? ActorName { get; set; }
    public List<string> ActorRoles { get; set; } = [];
    public string RevisionId { get; set; } = "";
    public string? Comment { get; set; }
    public string CreatedAt { get; set; } = "";

    public static VerdictDocument From(Verdict verdict) =>
        new()
        {
            Kind = verdict.Kind.ToString(),
            ActorUid = verdict.Actor.Uid,
            ActorName = verdict.Actor.Name,
            ActorRoles = verdict.Actor.Roles.Select(role => role.ToString()).ToList(),
            RevisionId = verdict.RevisionId,
            Comment = verdict.Comment,
            CreatedAt = verdict.CreatedAt,
        };

    public Verdict ToVerdict() =>
        new(
            Enum.Parse<VerdictType>(Kind),
            new Actor(ActorUid, ActorName, ActorRoles.Select(Enum.Parse<Role>).ToList()),
            RevisionId,
            Comment,
            CreatedAt);
}

public sealed class VerificationDocument
{
    public string Slug { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string? RunId { get; set; }
    public string ReportedAt { get; set; } = "";

    public static VerificationDocument From(VerificationEntry entry) =>
        new()
        {
            Slug = entry.Slug,
            Outcome = entry.Outcome.ToString(),
            RunId = entry.RunId,
            ReportedAt = entry.ReportedAt,
        };

    public VerificationEntry ToEntry() =>
        new(Slug, Enum.Parse<VerificationOutcome>(Outcome), RunId, ReportedAt);
}
