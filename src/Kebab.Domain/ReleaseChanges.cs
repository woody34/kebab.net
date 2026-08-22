namespace Kebab.Domain;

public sealed record ReleaseChanges(
    string? PreviousVersion,
    string? CurrentVersion,
    IReadOnlyList<string> ChangedSections);

public static class ReleaseChangeSet
{
    private const string Title = "Title";
    private const string Overview = "Overview";

    public static ReleaseChanges? Derive(Article article)
    {
        var current = article.PublishedRevision();
        if (current is null)
        {
            return null;
        }

        var previous = PreviousRelease(article, current.Id);
        if (previous is null)
        {
            return null;
        }

        return new ReleaseChanges(
            previous.Version,
            current.Version,
            ChangedSections(previous.Body, current.Body));
    }

    private static ArticleRevision? PreviousRelease(Article article, string currentRevisionId)
    {
        var release = VersionHistory.PublishedReleases(article)
            .FirstOrDefault(candidate => candidate.RevisionId != currentRevisionId);
        return release is null ? null : article.Revision(release.RevisionId);
    }

    private static List<string> ChangedSections(string previous, string current)
    {
        var previousSections = Sections(previous);
        var currentSections = Sections(current);
        var changed = currentSections
            .Where(section => !MatchesNamed(previousSections, section))
            .Select(section => section.Name)
            .ToList();
        changed.AddRange(
            previousSections
                .Where(section => Named(currentSections, section.Name) is null)
                .Select(section => section.Name));
        return changed;
    }

    private static bool MatchesNamed(IReadOnlyList<Section> other, Section section)
    {
        var found = Named(other, section.Name);
        return found is not null && found.Content == section.Content;
    }

    private static Section? Named(IReadOnlyList<Section> sections, string name) =>
        sections.FirstOrDefault(section => section.Name == name);

    private static List<Section> Sections(string body)
    {
        var sections = new List<Section> { new(Title, ""), new(Overview, "") };
        var overview = 1;
        var current = overview;
        foreach (var line in body.Split('\n'))
        {
            var number = Versioning.StepNumber(line);
            if (number is not null)
            {
                sections.Add(new($"Step {number}", ""));
                current = sections.Count - 1;
            }

            var target = line.StartsWith("# ", StringComparison.Ordinal) && current == overview
                ? 0
                : current;
            AppendLine(sections[target], line);
        }

        return sections;
    }

    private static void AppendLine(Section section, string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        if (section.Content.Length > 0)
        {
            section.Content += "\n";
        }

        section.Content += trimmed;
    }

    private sealed class Section(string name, string content)
    {
        public string Name { get; } = name;
        public string Content { get; set; } = content;
    }
}
