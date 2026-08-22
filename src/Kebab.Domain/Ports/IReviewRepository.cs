namespace Kebab.Domain;

public interface IReviewRepository
{
    Task<Result<Review?, PortError>> FindOpenByArticle(Article article);
    Task<Result<Review?, PortError>> FindByArticleId(string articleId);
    Task<Result<Review, PortError>> Save(Review review);
    Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId);
}
