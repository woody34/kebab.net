namespace Kebab.Domain;

public sealed record PublishedVersion(string? Version, string PublishedAt, bool Current);

internal sealed record Release(string RevisionId, string PublishedAt, int Recorded);

public static class VersionHistory
{
    internal static List<Release> PublishedReleases(Article article)
    {
        var latest = new List<Release>();
        var recorded = 0;
        foreach (var entry in article.Audit())
        {
            if (entry.Event != ArticleEventType.Published)
            {
                recorded++;
                continue;
            }

            var known = latest.FindIndex(release => release.RevisionId == entry.RevisionId);
            if (known >= 0)
            {
                latest[known] = new Release(entry.RevisionId, entry.CreatedAt, recorded);
            }
            else
            {
                latest.Add(new Release(entry.RevisionId, entry.CreatedAt, recorded));
            }

            recorded++;
        }

        return latest
            .OrderByDescending(release => release.PublishedAt)
            .ThenByDescending(release => release.Recorded)
            .ToList();
    }

    public static IReadOnlyList<PublishedVersion> Derive(Article article) =>
        PublishedReleases(article)
            .Select(release => new PublishedVersion(
                article.Revision(release.RevisionId)?.Version,
                release.PublishedAt,
                article.PublishedRevisionId == release.RevisionId))
            .ToList();
}
