using Kebab.Domain;

namespace Kebab.Application;

public sealed record ReviewQueueView(
    IReadOnlyList<Article> InReview,
    IReadOnlyList<Article> Approved,
    IReadOnlyList<Article> Stale);

public sealed record ReviewDetailView(
    Article Article,
    Review? Review,
    ArticleRevision? Head,
    ArticleRevision? Published);

/// <summary>
/// Read models for the review surfaces, assembled here so the controller stays
/// a mapper and the repositories stay out of transport.
/// </summary>
public sealed class ReviewService(
    IArticleRepository articles,
    IReviewRepository reviews,
    IVerificationRepository verifications)
{
    public async Task<Result<ReviewQueueView, PortError>> Queue()
    {
        var inReview = await articles.FindByRevisionStatus(ArticleStatus.InReview);
        if (!inReview.IsOk)
        {
            return Result<ReviewQueueView, PortError>.Err(inReview.Error!);
        }

        var approved = await articles.FindByRevisionStatus(ArticleStatus.Approved);
        if (!approved.IsOk)
        {
            return Result<ReviewQueueView, PortError>.Err(approved.Error!);
        }

        var published = await articles.FindPublished();
        if (!published.IsOk)
        {
            return Result<ReviewQueueView, PortError>.Err(published.Error!);
        }

        var rows = published.Value ?? [];
        var bySlug = await verifications.FindBySlugs(rows.Select(article => article.Slug).ToList());
        if (!bySlug.IsOk)
        {
            return Result<ReviewQueueView, PortError>.Err(bySlug.Error!);
        }

        var stale = rows
            .Where(article =>
                bySlug.Value!.TryGetValue(article.Slug, out var verification)
                && verification.Outcome == VerificationOutcome.Failed)
            .ToList();
        return Result<ReviewQueueView, PortError>.Ok(
            new ReviewQueueView(inReview.Value ?? [], approved.Value ?? [], stale));
    }

    public async Task<Result<ReviewDetailView?, PortError>> Detail(string articleId)
    {
        var found = await articles.FindById(articleId);
        if (!found.IsOk)
        {
            return Result<ReviewDetailView?, PortError>.Err(found.Error!);
        }

        if (found.Value is not { } article)
        {
            return Result<ReviewDetailView?, PortError>.Ok(null);
        }

        var latest = await reviews.FindByArticleId(articleId);
        if (!latest.IsOk)
        {
            return Result<ReviewDetailView?, PortError>.Err(latest.Error!);
        }

        var review = latest.Value;
        var head = review is null ? null : article.Revision(review.HeadRevisionId);
        return Result<ReviewDetailView?, PortError>.Ok(
            new ReviewDetailView(article, review, head, article.PublishedRevision()));
    }
}
