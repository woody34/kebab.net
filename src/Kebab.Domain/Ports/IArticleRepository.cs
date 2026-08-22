namespace Kebab.Domain;

public interface IArticleRepository
{
    Task<Result<Article?, PortError>> FindBySlug(string slug);
    Task<Result<Article?, PortError>> FindById(string id);
    Task<Result<Article, PortError>> Create(Article article);
    Task<Result<Article, PortError>> Save(Article article);
    Task<Result<IReadOnlyList<Article>, PortError>> FindPublished();
    Task<Result<IReadOnlyList<Article>, PortError>> FindByRevisionStatus(ArticleStatus status);
}
