using Kebab.Domain;

namespace Kebab.Application;

/// <summary>A published article paired with its latest verification, for list surfaces.</summary>
public sealed record PublishedListing(Article Article, VerificationEntry? Verification);

public sealed class ReaderService(
    IArticleRepository articles,
    IVerificationRepository verifications)
{
    public async Task<Result<IReadOnlyList<PublishedListing>, PortError>> ListPublished()
    {
        var published = await articles.FindPublished();
        if (!published.IsOk)
        {
            return Result<IReadOnlyList<PublishedListing>, PortError>.Err(published.Error!);
        }

        var rows = published.Value ?? [];
        var bySlug = await verifications.FindBySlugs(rows.Select(article => article.Slug).ToList());
        if (!bySlug.IsOk)
        {
            return Result<IReadOnlyList<PublishedListing>, PortError>.Err(bySlug.Error!);
        }

        return Result<IReadOnlyList<PublishedListing>, PortError>.Ok(rows
            .Select(article => new PublishedListing(
                article,
                bySlug.Value!.TryGetValue(article.Slug, out var entry) ? entry : null))
            .ToList());
    }

    public async Task<(Article Article, VerificationEntry? Verification)?> ReadPublished(string slug)
    {
        var article = (await articles.FindBySlug(slug)).Value;
        if (article?.PublishedRevision() is null)
        {
            return null;
        }

        var verification = (await verifications.FindBySlug(slug)).Value;
        return (article, verification);
    }
}
