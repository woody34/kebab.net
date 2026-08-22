using System.Text.RegularExpressions;

namespace Kebab.Domain;

public static class Versioning
{
    public const string InitialVersion = "1.0";

    private static readonly Regex StepHeading = new(
        @"^### Step (?<n>\d+):",
        RegexOptions.Compiled);

    public static uint? StepNumber(string line)
    {
        if (!line.StartsWith("### Step ", StringComparison.Ordinal))
        {
            return null;
        }

        var rest = line["### Step ".Length..];
        var digits = 0;
        while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
        {
            digits++;
        }

        if (digits == 0 || digits >= rest.Length || rest[digits] != ':')
        {
            return null;
        }

        return uint.TryParse(rest[..digits], out var number) ? number : null;
    }

    public static int CountSteps(string body) =>
        body.Split('\n').Count(line => StepNumber(line) is not null);

    public static string NextPublishedVersion(Article article, string body)
    {
        var previous = article.PublishedRevision();
        if (previous is null)
        {
            return InitialVersion;
        }

        var (major, minor) = ParseVersion(previous.Version);
        if (CountSteps(body) == CountSteps(previous.Body))
        {
            return $"{major}.{minor + 1}";
        }

        return $"{major + 1}.0";
    }

    private static (uint Major, uint Minor) ParseVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (1, 0);
        }

        var parts = value.Trim().Split('.');
        if (parts.Length != 2
            || !uint.TryParse(parts[0], out var major)
            || !uint.TryParse(parts[1], out var minor))
        {
            return (1, 0);
        }

        return (major, minor);
    }

    // Keep a compiled regex available for callers that want the spec's
    // ^### Step \d+: count without relying on the line parser.
    public static int CountStepHeadings(string body) =>
        body.Split('\n').Count(line => StepHeading.IsMatch(line));
}
