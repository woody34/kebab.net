namespace Kebab.Domain;

public interface IReviewRepository
{
    Task<Result<Review?, PortError>> FindOpenByArticle(Article article);
    Task<Result<Review?, PortError>> FindByArticleId(string articleId);
    Task<Result<Review, PortError>> Save(Review review);
    Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId);

    /// <summary>
    /// Write only what <see cref="Review.Changes"/> reports. A review accretes
    /// a verdict and its comment on every decision, so recording one through
    /// <see cref="Save"/> rewrites every earlier one. As with articles, a store
    /// that cannot update inside a document falls back to <see cref="Save"/>.
    /// </summary>
    Task<Result<Review, PortError>> Patch(Review review, ReviewPatch patch) => Save(review);
}
