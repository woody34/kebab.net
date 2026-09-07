namespace Kebab.Domain;

public interface IArticleRepository
{
    Task<Result<Article?, PortError>> FindBySlug(string slug);
    Task<Result<Article?, PortError>> FindById(string id);
    Task<Result<Article, PortError>> Create(Article article);
    Task<Result<Article, PortError>> Save(Article article);

    /// <summary>
    /// Write only what <see cref="Article.Changes"/> reports. An article holds
    /// every revision body it has ever had, so replacing the whole record to
    /// move one revision's status rewrites the lot to change six characters.
    ///
    /// <paramref name="article"/> is already the new truth, so a store that
    /// cannot update inside a document falls back to <see cref="Save"/> and is
    /// no worse off than before this existed. Callers may therefore always
    /// prefer this once they know their change set.
    /// </summary>
    Task<Result<Article, PortError>> Patch(Article article, ArticlePatch patch) => Save(article);

    Task<Result<IReadOnlyList<Article>, PortError>> FindPublished();
    Task<Result<IReadOnlyList<Article>, PortError>> FindByRevisionStatus(ArticleStatus status);
}
