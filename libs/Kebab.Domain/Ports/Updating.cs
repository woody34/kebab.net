namespace Kebab.Domain;

/// <summary>
/// Persist a record that is already stored, the cheapest correct way: a patch
/// when the unit of work described what it changed, a whole-record save when
/// it did not. Not for a record that has never been stored — <c>Create</c>
/// does that, and a patch has nothing to attach itself to.
/// </summary>
public static class Updating
{
    public static Task<Result<Article, PortError>> Update(
        this IArticleRepository articles,
        Article article) =>
        article.Changes() is { } patch ? articles.Patch(article, patch) : articles.Save(article);

    public static Task<Result<Review, PortError>> Update(
        this IReviewRepository reviews,
        Review review) =>
        review.Changes() is { } patch ? reviews.Patch(review, patch) : reviews.Save(review);
}
