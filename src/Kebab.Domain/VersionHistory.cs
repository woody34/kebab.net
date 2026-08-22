namespace Kebab.Domain;

public sealed record PublishedVersion(string? Version, string PublishedAt, bool Current);

internal sealed record Release(string RevisionId, string PublishedAt, int Recorded);

public static class VersionHistory
{
    internal static List<Release> PublishedReleases(Article article)
    {
        var latest = new List<Release>();
        var audit = article.Audit();
        for (var recorded = 0; recorded < audit.Count; recorded++)
        {
            var entry = audit[recorded];
            if (entry.Event != ArticleEventType.Published)
            {
                continue;
            }

            var release = new Release(entry.RevisionId, entry.CreatedAt, recorded);
            var known = latest.FindIndex(candidate => candidate.RevisionId == entry.RevisionId);
            if (known >= 0)
            {
                latest[known] = release;
            }
            else
            {
                latest.Add(release);
            }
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
