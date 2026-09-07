using Kebab.Domain;

namespace Kebab.Infrastructure.Memory;

public sealed class InMemoryArticleRepository : IArticleRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ArticleState> _articles = [];

    public Task<Result<Article?, PortError>> FindBySlug(string slug)
    {
        lock (_gate)
        {
            var match = _articles.Values.FirstOrDefault(article => article.Slug == slug);
            return Task.FromResult(Result<Article?, PortError>.Ok(match is null ? null : Article.FromState(Copy(match))));
        }
    }

    public Task<Result<Article?, PortError>> FindById(string id)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<Article?, PortError>.Ok(
                _articles.TryGetValue(id, out var state) ? Article.FromState(Copy(state)) : null));
        }
    }

    public Task<Result<Article, PortError>> Create(Article article)
    {
        lock (_gate)
        {
            if (_articles.Values.Any(stored => stored.Slug == article.Slug))
            {
                return Task.FromResult(Result<Article, PortError>.Err(new PortError.SlugConflict(article.Slug)));
            }

            _articles[article.Id] = Copy(article.ToState());
            return Task.FromResult(Result<Article, PortError>.Ok(Article.FromState(Copy(_articles[article.Id]))));
        }
    }

    public Task<Result<Article, PortError>> Save(Article article)
    {
        lock (_gate)
        {
            // Mirror the Mongo adapter, where the unique slug index also rejects
            // an upsert-created document that collides with another article.
            if (_articles.Values.Any(stored => stored.Slug == article.Slug && stored.Id != article.Id))
            {
                return Task.FromResult(Result<Article, PortError>.Err(new PortError.SlugConflict(article.Slug)));
            }

            _articles[article.Id] = Copy(article.ToState());
            return Task.FromResult(Result<Article, PortError>.Ok(Article.FromState(Copy(_articles[article.Id]))));
        }
    }

    /// <summary>
    /// Applies the patch to the stored state rather than taking the caller's
    /// article, so a change the patch failed to describe does not survive the
    /// round trip and the conformance suite catches it.
    /// </summary>
    public Task<Result<Article, PortError>> Patch(Article article, ArticlePatch patch)
    {
        lock (_gate)
        {
            if (!_articles.TryGetValue(article.Id, out var stored))
            {
                return Task.FromResult(Result<Article, PortError>.Err(new PortError.Backend(
                    $"Cannot patch article {article.Id}: it is not stored")));
            }

            _articles[article.Id] = Copy(stored.Apply(patch));
            return Task.FromResult(Result<Article, PortError>.Ok(Article.FromState(Copy(_articles[article.Id]))));
        }
    }

    public Task<Result<IReadOnlyList<Article>, PortError>> FindPublished()
    {
        lock (_gate)
        {
            var articles = _articles.Values
                .Select(state => Article.FromState(Copy(state)))
                .Where(article => article.PublishedRevision() is not null)
                .OrderBy(article => article.Slug, StringComparer.Ordinal)
                .ToList();
            return Task.FromResult(Result<IReadOnlyList<Article>, PortError>.Ok(articles));
        }
    }

    public Task<Result<IReadOnlyList<Article>, PortError>> FindByRevisionStatus(ArticleStatus status)
    {
        lock (_gate)
        {
            var articles = _articles.Values
                .Select(state => Article.FromState(Copy(state)))
                .Where(article => article.Revisions().Any(revision => revision.Status == status))
                .OrderBy(article => article.Slug, StringComparer.Ordinal)
                .ToList();
            return Task.FromResult(Result<IReadOnlyList<Article>, PortError>.Ok(articles));
        }
    }

    private static ArticleState Copy(ArticleState state) =>
        new(
            state.Id,
            state.Slug,
            state.Category,
            state.Title,
            state.PublishedRevisionId,
            state.Revisions.Select(CloneRevision).ToList(),
            [.. state.Audit]);

    private static ArticleRevision CloneRevision(ArticleRevision revision) =>
        ArticleRevision.Rehydrate(
            revision.Id,
            revision.Status,
            revision.Body,
            revision.SourceRunId,
            revision.FeatureFlag,
            [.. revision.Tags],
            [.. revision.RelatedSlugs],
            [.. revision.AssetKeys],
            [.. revision.Notifications],
            [.. revision.Standards],
            revision.Version,
            revision.CreatedAt,
            revision.CreatedBy,
            [.. revision.AssetSizes]);
}

public sealed class InMemoryReviewRepository : IReviewRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Review> _reviews = [];

    public Task<Result<Review?, PortError>> FindOpenByArticle(Article article)
    {
        lock (_gate)
        {
            var open = Reviews.FirstOpen(
                _reviews.Values.Where(review => review.ArticleId == article.Id)
                    .OrderByDescending(review => review.CreatedAt),
                article);
            return Task.FromResult(Result<Review?, PortError>.Ok(open is null ? null : Clone(open)));
        }
    }

    public Task<Result<Review?, PortError>> FindByArticleId(string articleId)
    {
        lock (_gate)
        {
            var review = _reviews.Values
                .Where(candidate => candidate.ArticleId == articleId)
                .OrderByDescending(candidate => candidate.CreatedAt)
                .FirstOrDefault();
            return Task.FromResult(Result<Review?, PortError>.Ok(review is null ? null : Clone(review)));
        }
    }

    public Task<Result<Review, PortError>> Save(Review review)
    {
        lock (_gate)
        {
            _reviews[review.Id] = Clone(review);
            return Task.FromResult(Result<Review, PortError>.Ok(Clone(review)));
        }
    }

    public Task<Result<Review, PortError>> Patch(Review review, ReviewPatch patch)
    {
        lock (_gate)
        {
            if (!_reviews.TryGetValue(review.Id, out var stored))
            {
                return Task.FromResult(Result<Review, PortError>.Err(new PortError.Backend(
                    $"Cannot patch review {review.Id}: it is not stored")));
            }

            _reviews[review.Id] = stored.Apply(patch);
            return Task.FromResult(Result<Review, PortError>.Ok(Clone(_reviews[review.Id])));
        }
    }

    public Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId)
    {
        lock (_gate)
        {
            var reviews = _reviews.Values
                .Where(review => review.ArticleId == articleId)
                .OrderByDescending(review => review.CreatedAt)
                .Select(Clone)
                .ToList();
            return Task.FromResult(Result<IReadOnlyList<Review>, PortError>.Ok(reviews));
        }
    }

    private static Review Clone(Review review) =>
        Review.Rehydrate(
            review.Id,
            review.ArticleId,
            review.Slug,
            review.BaseRevisionId,
            review.HeadRevisionId,
            review.CommitRevisionIds,
            review.Assignees,
            review.Verdicts,
            review.CreatedAt,
            review.CreatedBy);
}

public sealed class InMemoryVerificationRepository : IVerificationRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<string, VerificationEntry> _entries = [];

    public Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry)
    {
        lock (_gate)
        {
            _entries[entry.Slug] = entry;
            return Task.FromResult(Result<VerificationEntry, PortError>.Ok(entry));
        }
    }

    public Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug)
    {
        lock (_gate)
        {
            return Task.FromResult(Result<VerificationEntry?, PortError>.Ok(
                _entries.TryGetValue(slug, out var entry) ? entry : null));
        }
    }

    public Task<Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>> FindBySlugs(
        IReadOnlyCollection<string> slugs)
    {
        lock (_gate)
        {
            var found = new Dictionary<string, VerificationEntry>(StringComparer.Ordinal);
            foreach (var slug in slugs)
            {
                if (_entries.TryGetValue(slug, out var entry))
                {
                    found[slug] = entry;
                }
            }

            return Task.FromResult(
                Result<IReadOnlyDictionary<string, VerificationEntry>, PortError>.Ok(found));
        }
    }
}
