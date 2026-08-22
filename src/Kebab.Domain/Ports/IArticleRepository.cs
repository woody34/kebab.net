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

public interface IReviewRepository
{
    Task<Result<Review?, PortError>> FindOpenByArticle(string articleId, Article article);
    Task<Result<Review?, PortError>> FindByArticleId(string articleId);
    Task<Result<Review, PortError>> Save(Review review);
    Task<Result<IReadOnlyList<Review>, PortError>> ListByArticle(string articleId);
}

public interface IVerificationRepository
{
    Task<Result<VerificationEntry, PortError>> Record(VerificationEntry entry);
    Task<Result<VerificationEntry?, PortError>> FindBySlug(string slug);
}

public interface IAssetStore
{
    Task<Result<string, PortError>> Put(string key, byte[] bytes, string contentType);
    Task<Result<byte[]?, PortError>> Get(string key);
    string UrlFor(string key);
}

public interface IAuthVerifier
{
    Task<Result<Session, AuthError>> Verify(string bearer);
}
